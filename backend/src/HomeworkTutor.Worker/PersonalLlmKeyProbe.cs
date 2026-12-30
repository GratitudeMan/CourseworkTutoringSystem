using HomeworkTutor.Application.Llm;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Infrastructure.Auth;
using HomeworkTutor.Infrastructure.Llm;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace HomeworkTutor.Worker;

/// <summary>
/// Worker 启动时同步探测：能否从库中解密个人模型 API Key（与 Api 共用 Jwt/LlmSettings 密钥）。
/// </summary>
public sealed class PersonalLlmKeyProbe(
    IServiceProvider serviceProvider,
    IOptions<JwtOptions> jwtOptions,
    IOptions<LlmSettingsOptions> llmOptions,
    ILogger<PersonalLlmKeyProbe> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var jwtKey = jwtOptions.Value.SigningKey?.Trim() ?? "";
        var encKey = llmOptions.Value.EncryptionKey?.Trim() ?? "";
        logger.LogInformation(
            "个人模型密钥配置: Jwt.SigningKeyLen={JwtLen}, LlmSettings.EncryptionKey配置={HasEnc}",
            jwtKey.Length,
            !string.IsNullOrEmpty(encKey));

        if (string.IsNullOrEmpty(encKey) && string.IsNullOrEmpty(jwtKey))
        {
            logger.LogError(
                "Worker 未配置 Jwt:SigningKey / LlmSettings:EncryptionKey，无法解密个人模型 Key，作业分析将回退 Cursor");
            return;
        }

        try
        {
            using var scope = serviceProvider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
            var llm = scope.ServiceProvider.GetRequiredService<IUserLlmSettingsService>();

            var rows = await db.Queryable<UserLlmSetting>()
                .Where(x => x.Enabled)
                .OrderBy(x => x.UserId)
                .Take(20)
                .ToListAsync(cancellationToken);

            if (rows.Count == 0)
            {
                logger.LogInformation("个人模型 Key 探测：当前无已启用的 UserLlmSettings");
                return;
            }

            var ok = 0;
            foreach (var row in rows)
            {
                var creds = await llm.ResolveEnabledAsync(row.UserId, cancellationToken);
                if (creds is null)
                {
                    logger.LogWarning(
                        "个人模型 Key 解密失败 userId={UserId} provider={Provider} model={Model}",
                        row.UserId, row.Provider, row.Model);
                    continue;
                }

                ok++;
                logger.LogInformation(
                    "个人模型 Key 可用 userId={UserId} provider={Provider} model={Model}",
                    row.UserId, creds.Provider, creds.Model);
            }

            if (ok == 0)
            {
                logger.LogError(
                    "个人模型 Key 探测全部失败（{Total} 条）。请确认 Worker 与 Api 的 Jwt:SigningKey / LlmSettings:EncryptionKey 完全一致",
                    rows.Count);
            }
            else
            {
                logger.LogInformation(
                    "个人模型 Key 探测完成：成功 {Ok}/{Total}，作业分析/变式题将优先走个人模型",
                    ok, rows.Count);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "个人模型 Key 探测异常");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
