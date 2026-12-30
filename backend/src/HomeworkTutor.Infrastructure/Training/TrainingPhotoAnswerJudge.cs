using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeworkTutor.Application.Llm;
using HomeworkTutor.Infrastructure.Analysis;
using HomeworkTutor.Infrastructure.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeworkTutor.Infrastructure.Training;

public interface ITrainingPhotoAnswerJudge
{
    Task<(bool IsCorrect, string Explanation)> JudgeAsync(
        string stem,
        string? standardAnswer,
        IReadOnlyList<string> imageKeys,
        CancellationToken ct,
        long studentId = 0);
}

/// <summary>应用题纸上解题步骤拍照判分：优先支持 vision 的个人模型，否则 Cursor。</summary>
public sealed class TrainingPhotoAnswerJudge(
    HttpClient http,
    ILocalHomeworkImageStore imageStore,
    IOptions<CursorOptions> options,
    IPersonalLlmGateway personalLlm,
    ILlmUsageLogger usageLogger,
    ILogger<TrainingPhotoAnswerJudge> logger) : ITrainingPhotoAnswerJudge
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<(bool IsCorrect, string Explanation)> JudgeAsync(
        string stem,
        string? standardAnswer,
        IReadOnlyList<string> imageKeys,
        CancellationToken ct,
        long studentId = 0)
    {
        if (imageKeys.Count == 0)
            return (false, "未上传解题过程图");

        var cfg = options.Value;
        var material = await imageStore.LoadMaterialAsync(imageKeys, ct);
        if (material.Images.Count == 0)
            return (false, "无法读取上传图片");

        var modelId = string.IsNullOrWhiteSpace(cfg.ModelId) ? "default" : cfg.ModelId;
        var prompt =
            "你是小学数学阅卷老师。学生在纸上写下应用题解题步骤并拍照上传。\n" +
            "请根据题干与参考答案，判断学生过程与最终结果是否正确。\n" +
            "【禁止联想】若图片模糊、字迹看不清、步骤残缺到无法确认写了什么：不要猜测对错与答案内容；\n" +
            "isCorrect 必须为 false，explanation 必须为「作答未识别成功」。\n" +
            "只有能看清书写内容时才可判对或判错并写点评。\n" +
            "只输出 JSON：{\"isCorrect\":true|false,\"explanation\":\"1-3句点评或作答未识别成功\",\"readable\":true|false}\n\n" +
            $"【题干】\n{stem}\n\n" +
            $"【参考答案】\n{standardAnswer ?? "（无）"}\n";

        var visionImages = material.Images.Select(x => (x.MimeType, x.Base64Data)).ToList();
        var personal = await personalLlm.TryCompleteAsync(
            null,
            studentId > 0 ? studentId : null,
            LlmUsageFeatures.PhotoJudge,
            "你是小学数学阅卷老师。只输出合法 JSON。",
            prompt,
            visionImages,
            forceImages: false,
            temperature: 0.1,
            maxTokens: 1024,
            timeoutSeconds: Math.Clamp(cfg.TutorTimeoutSeconds > 0 ? cfg.TutorTimeoutSeconds : 90, 45, 180),
            null,
            null,
            ct);
        if (personal is { Ok: true } && !string.IsNullOrWhiteSpace(personal.Content))
        {
            logger.LogInformation("拍照判题使用个人模型 {Provider}/{Model}", personal.Provider, personal.Model);
            return ParseJudge(personal.Content);
        }

        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.ApiKey))
            return (false, "判题服务未配置，请稍后重试");

        var createBody = new
        {
            name = $"train-photo-{Guid.NewGuid():N}"[..28],
            prompt = new
            {
                text = prompt,
                images = material.Images.Select(x => new { data = x.Base64Data, mimeType = x.MimeType }).ToArray()
            },
            model = new { id = modelId }
        };

        var sw = Stopwatch.StartNew();
        string? externalId = null;
        try
        {
            using var createRequest = new HttpRequestMessage(HttpMethod.Post, $"{cfg.BaseUrl.TrimEnd('/')}/v1/agents")
            {
                Content = JsonContent.Create(createBody, options: JsonOptions)
            };
            createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);

            using var createResponse = await http.SendAsync(createRequest, ct);
            var createRaw = await createResponse.Content.ReadAsStringAsync(ct);
            if (!createResponse.IsSuccessStatusCode)
            {
                logger.LogError("训练拍照判题创建失败 {Status}: {Body}", (int)createResponse.StatusCode, Truncate(createRaw));
                sw.Stop();
                await LogAsync(modelId, false, (int)sw.ElapsedMilliseconds, $"create HTTP {(int)createResponse.StatusCode}", null, studentId, ct);
                return (false, "自动判题失败，请重试");
            }

            var createPayload = JsonSerializer.Deserialize<CursorCreateResponse>(createRaw, JsonOptions);
            var agentId = createPayload?.Agent?.Id;
            var runId = createPayload?.Run?.Id;
            if (string.IsNullOrWhiteSpace(agentId) || string.IsNullOrWhiteSpace(runId))
            {
                sw.Stop();
                await LogAsync(modelId, false, (int)sw.ElapsedMilliseconds, "missing agent/run id", null, studentId, ct);
                return (false, "自动判题失败，请重试");
            }

            externalId = $"{agentId}/{runId}";
            var timeout = Math.Clamp(cfg.TutorTimeoutSeconds > 0 ? cfg.TutorTimeoutSeconds : 90, 45, 180);
            var deadline = DateTime.UtcNow.AddSeconds(timeout);
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(2, cfg.PollIntervalSeconds)), ct);

                using var runRequest = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"{cfg.BaseUrl.TrimEnd('/')}/v1/agents/{agentId}/runs/{runId}");
                runRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);
                using var runResponse = await http.SendAsync(runRequest, ct);
                var runRaw = await runResponse.Content.ReadAsStringAsync(ct);
                if (!runResponse.IsSuccessStatusCode) continue;

                var runPayload = JsonSerializer.Deserialize<CursorRunResponse>(runRaw, JsonOptions);
                var status = runPayload?.Status?.ToUpperInvariant();
                if (status is "ERROR" or "CANCELLED" or "EXPIRED")
                {
                    sw.Stop();
                    await LogAsync(modelId, false, (int)sw.ElapsedMilliseconds, status, externalId, studentId, ct);
                    return (false, "自动判题中断，请重试");
                }
                if (status != "FINISHED") continue;

                var judged = ParseJudge(runPayload?.Result);
                sw.Stop();
                await LogAsync(modelId, true, (int)sw.ElapsedMilliseconds, null, externalId, studentId, ct);
                return judged;
            }

            sw.Stop();
            await LogAsync(modelId, false, (int)sw.ElapsedMilliseconds, "timeout", externalId, studentId, ct);
            return (false, "自动判题超时，请重试");
        }
        catch (Exception ex)
        {
            if (sw.IsRunning) sw.Stop();
            await LogAsync(modelId, false, (int)sw.ElapsedMilliseconds, Truncate(ex.Message), externalId, studentId, ct);
            throw;
        }
    }

    private Task LogAsync(
        string modelId,
        bool success,
        int latencyMs,
        string? error,
        string? externalId,
        long studentId,
        CancellationToken ct) =>
        usageLogger.LogAsync(new LlmUsageEvent(
            Feature: LlmUsageFeatures.PhotoJudge,
            Provider: "cursor",
            Model: modelId,
            LatencyMs: latencyMs,
            Success: success,
            ErrorMessage: error,
            StudentId: studentId > 0 ? studentId : null,
            ExternalId: externalId), ct);

    private static (bool IsCorrect, string Explanation) ParseJudge(string? result)
    {
        try
        {
            var json = AnalysisJsonParser.ExtractJson(result ?? "");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var ok = root.TryGetProperty("isCorrect", out var c) && c.ValueKind == JsonValueKind.True;
            var exp = root.TryGetProperty("explanation", out var e) ? e.GetString()?.Trim() : null;
            var readable = !root.TryGetProperty("readable", out var r) || r.ValueKind != JsonValueKind.False;
            if (!readable
                || string.Equals(exp, AnalysisAnswerGuard.UnrecognizedAnswer, StringComparison.Ordinal)
                || (exp?.Contains(AnalysisAnswerGuard.UnrecognizedAnswer, StringComparison.Ordinal) ?? false)
                || (exp?.Contains("看不清", StringComparison.Ordinal) ?? false)
                || (exp?.Contains("无法识别", StringComparison.Ordinal) ?? false))
            {
                return (false, AnalysisAnswerGuard.UnrecognizedAnswer);
            }

            return (ok, string.IsNullOrWhiteSpace(exp) ? (ok ? "过程与结果正确" : "过程或结果有误") : exp!);
        }
        catch
        {
            return (false, AnalysisAnswerGuard.UnrecognizedAnswer);
        }
    }

    private static string Truncate(string? s, int n = 200)
    {
        s = s?.Trim() ?? "";
        return s.Length <= n ? s : s[..n] + "…";
    }

    private sealed class CursorCreateResponse
    {
        public CursorRef? Agent { get; set; }
        public CursorRef? Run { get; set; }
    }

    private sealed class CursorRef
    {
        public string? Id { get; set; }
    }

    private sealed class CursorRunResponse
    {
        public string? Status { get; set; }
        public string? Result { get; set; }
    }
}
