using HomeworkTutor.Application.Llm;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Logging;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Llm;

public class UserLlmSettingsService(
    ISqlSugarClient db,
    ISecretProtector protector,
    IOpenAiCompatibleChatClient chatClient,
    ILogger<UserLlmSettingsService> logger) : IUserLlmSettingsService
{
    public IReadOnlyList<LlmProviderInfoDto> ListProviders() => LlmProviderCatalog.All;

    public async Task<UserLlmSettingsDto?> GetAsync(long userId, CancellationToken ct)
    {
        var row = await LoadAsync(userId, ct);
        return row is null ? null : MapDto(row);
    }

    public async Task<UserLlmSettingsDto> UpsertAsync(long userId, UpsertUserLlmSettingsRequest request, CancellationToken ct)
    {
        if (userId <= 0) throw new ArgumentException("invalid userId");
        var provider = (request.Provider ?? "").Trim().ToLowerInvariant();
        if (LlmProviderCatalog.Find(provider) is null)
            throw new ArgumentException("不支持的模型供应商，请选择列表中的选项");

        var model = LlmProviderCatalog.ResolveModel(provider, request.Model);
        string? baseUrl = string.IsNullOrWhiteSpace(request.BaseUrl) ? null : request.BaseUrl.Trim().TrimEnd('/');
        if (provider == LlmProviderCatalog.Custom && string.IsNullOrWhiteSpace(baseUrl))
            throw new ArgumentException("自定义供应商必须填写 BaseUrl");

        // Validate resolvable URL / model early
        _ = LlmProviderCatalog.ResolveBaseUrl(provider, baseUrl);

        var existing = await LoadAsync(userId, ct);
        var now = AppClock.ChinaNow;

        // 仅关闭启用：无 Key 且库中无配置 → 视为 Cursor 兜底，不强制 Key
        if (existing is null && !request.Enabled && string.IsNullOrWhiteSpace(request.ApiKey))
        {
            return new UserLlmSettingsDto(
                provider,
                LlmProviderCatalog.DisplayName(provider),
                baseUrl,
                model,
                "",
                false,
                false,
                "未配置个人模型；问 AI 使用平台");
        }

        string cipher;
        if (existing is null)
        {
            if (string.IsNullOrWhiteSpace(request.ApiKey))
                throw new ArgumentException("请填写 API Key");
            cipher = protector.Protect(request.ApiKey.Trim());
        }
        else if (!string.IsNullOrWhiteSpace(request.ApiKey))
        {
            cipher = protector.Protect(request.ApiKey.Trim());
        }
        else
        {
            cipher = existing.ApiKeyCipher;
        }

        if (existing is null)
        {
            await db.Insertable(new UserLlmSetting
            {
                UserId = userId,
                Provider = provider,
                BaseUrl = baseUrl,
                Model = model,
                ApiKeyCipher = cipher,
                Enabled = request.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
            }).ExecuteCommandAsync(ct);
        }
        else
        {
            existing.Provider = provider;
            existing.BaseUrl = baseUrl;
            existing.Model = model;
            existing.ApiKeyCipher = cipher;
            existing.Enabled = request.Enabled;
            existing.UpdatedAt = now;
            await db.Updateable(existing)
                .UpdateColumns(x => new
                {
                    x.Provider,
                    x.BaseUrl,
                    x.Model,
                    x.ApiKeyCipher,
                    x.Enabled,
                    x.UpdatedAt
                })
                .ExecuteCommandAsync(ct);
        }

        var saved = await LoadAsync(userId, ct) ?? throw new InvalidOperationException("save failed");
        return MapDto(saved);
    }

    public async Task DeleteAsync(long userId, CancellationToken ct)
    {
        await db.Deleteable<UserLlmSetting>().Where(x => x.UserId == userId).ExecuteCommandAsync(ct);
    }

    public async Task<LlmConnectionTestResult> TestAsync(long userId, TestUserLlmSettingsRequest? request, CancellationToken ct)
    {
        string provider;
        string model;
        string baseUrl;
        string apiKey;

        if (request is not null && !string.IsNullOrWhiteSpace(request.ApiKey))
        {
            provider = (request.Provider ?? LlmProviderCatalog.DeepSeek).Trim().ToLowerInvariant();
            if (LlmProviderCatalog.Find(provider) is null)
                return new LlmConnectionTestResult(false, provider, request.Model ?? "", "不支持的供应商");
            model = LlmProviderCatalog.ResolveModel(provider, request.Model);
            try
            {
                baseUrl = LlmProviderCatalog.ResolveBaseUrl(provider, request.BaseUrl);
            }
            catch (Exception ex)
            {
                return new LlmConnectionTestResult(false, provider, model, ex.Message);
            }
            apiKey = request.ApiKey.Trim();
        }
        else
        {
            var row = await LoadAsync(userId, ct);
            if (row is null || !row.Enabled)
                return new LlmConnectionTestResult(false, LlmProviderCatalog.Cursor, "",
                    "尚未启用个人模型配置；问 AI 将使用平台兜底");
            provider = row.Provider;
            model = row.Model;
            try
            {
                baseUrl = LlmProviderCatalog.ResolveBaseUrl(provider, row.BaseUrl);
                apiKey = protector.Unprotect(row.ApiKeyCipher);
            }
            catch (Exception ex)
            {
                return new LlmConnectionTestResult(false, provider, model, "读取已保存 Key 失败: " + ex.Message);
            }
        }

        var result = await chatClient.CompleteAsync(new OpenAiChatRequest(
            provider,
            baseUrl,
            model,
            apiKey,
            "请只回复四个字：连通成功",
            Usage: new LlmCallContext(LlmUsageFeatures.LlmTest, UserId: userId)), ct);

        return new LlmConnectionTestResult(
            result.Ok,
            provider,
            model,
            result.Ok
                ? $"连通成功（延迟 {result.LatencyMs}ms）：{(result.Content ?? "").Trim()}"
                : result.Message,
            result.LatencyMs);
    }

    public async Task<ResolvedUserLlmCredentials?> ResolveEnabledAsync(long userId, CancellationToken ct)
    {
        var row = await LoadAsync(userId, ct);
        if (row is null || !row.Enabled) return null;
        try
        {
            var key = protector.Unprotect(row.ApiKeyCipher);
            var baseUrl = LlmProviderCatalog.ResolveBaseUrl(row.Provider, row.BaseUrl);
            var model = LlmProviderCatalog.ResolveModel(row.Provider, row.Model);
            return new ResolvedUserLlmCredentials(row.Provider, baseUrl, model, key);
        }
        catch (Exception ex)
        {
            // 常见于 Worker 与 Api 的 Jwt/LlmSettings:EncryptionKey 不一致，导致无法解密个人 Key
            logger.LogError(
                ex,
                "无法解密个人模型 API Key（userId={UserId}, provider={Provider}）。请确认 Worker 与 Api 的 Jwt:SigningKey / LlmSettings:EncryptionKey 一致",
                userId,
                row.Provider);
            return null;
        }
    }

    private async Task<UserLlmSetting?> LoadAsync(long userId, CancellationToken ct)
    {
        var rows = await db.Queryable<UserLlmSetting>()
            .Where(x => x.UserId == userId)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count == 0 ? null : rows[0];
    }

    private static UserLlmSettingsDto MapDto(UserLlmSetting row)
    {
        var name = LlmProviderCatalog.DisplayName(row.Provider);
        var masked = MaskKeyHint(row.ApiKeyCipher);
        var route = row.Enabled
            ? $"问 AI / 作业分析优先使用 {name}；作业上传不限次且不回退平台；问 AI 失败仍可回退平台"
            : "已保存但未启用；问 AI / 作业分析使用平台（每日限次）";
        return new UserLlmSettingsDto(
            row.Provider,
            name,
            row.BaseUrl,
            row.Model,
            masked,
            !string.IsNullOrWhiteSpace(row.ApiKeyCipher),
            row.Enabled,
            route);
    }

    /// <summary>Do not leak cipher; show stable placeholder.</summary>
    private static string MaskKeyHint(string cipher) =>
        string.IsNullOrWhiteSpace(cipher) ? "" : "••••••••（已保存，重新输入可更换）";
}
