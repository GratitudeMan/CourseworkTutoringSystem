using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeworkTutor.Application.Chat;
using HomeworkTutor.Application.Llm;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Infrastructure.Analysis;
using HomeworkTutor.Infrastructure.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Chat;

/// <summary>
/// 问 AI：优先用户配置的主流大模型（OpenAI 兼容），失败或未配置时回退平台 Cursor，再失败则启发式文案。
/// </summary>
public class TutorLlmService(
    HttpClient http,
    IOptions<CursorOptions> options,
    ILocalHomeworkImageStore imageStore,
    IUserLlmSettingsService llmSettings,
    IOpenAiCompatibleChatClient openAiChat,
    ILlmUsageLogger usageLogger,
    ISqlSugarClient db,
    ILogger<TutorLlmService> logger) : ITutorLlmService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<TutorLlmResult> ReplyAsync(long studentId, TutorContext context, string userMessage, CancellationToken ct)
    {
        try
        {
            return await ReplyCoreAsync(studentId, context, userMessage, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 含 HttpClient 超时 TaskCanceledException：必须兜底，不能让前端看到「发送失败」
            logger.LogWarning(ex, "Tutor reply unexpected error; using heuristic");
            return new TutorLlmResult(
                HeuristicReply(context, userMessage),
                LlmProviderCatalog.Heuristic,
                UsedFallback: true);
        }
    }

    private async Task<TutorLlmResult> ReplyCoreAsync(long studentId, TutorContext context, string userMessage, CancellationToken ct)
    {
        var images = await LoadDiagramImagesAsync(context, ct);
        var hasImages = images is { Count: > 0 };
        var prompt = TutorPromptBuilder.Build(context, userMessage, hasImages);

        var userId = await ResolveUserIdAsync(studentId, ct);
        var userAttempted = false;
        if (userId > 0)
        {
            var creds = await llmSettings.ResolveEnabledAsync(userId, ct);
            if (creds is not null)
            {
                userAttempted = true;
                IReadOnlyList<(string MimeType, string Base64Data)>? vision = null;
                if (hasImages && LlmProviderCatalog.SupportsVision(creds.Provider))
                    vision = images!;

                var userResult = await openAiChat.CompleteAsync(new OpenAiChatRequest(
                    creds.Provider,
                    creds.BaseUrl,
                    creds.Model,
                    creds.ApiKey,
                    prompt,
                    vision,
                    new LlmCallContext(LlmUsageFeatures.TutorChat, userId, studentId)), ct);

                if (userResult.Ok && !string.IsNullOrWhiteSpace(userResult.Content))
                {
                    logger.LogInformation("Tutor reply via user LLM {Provider}/{Model}", creds.Provider, creds.Model);
                    return new TutorLlmResult(CleanTutorResult(userResult.Content)!, creds.Provider, UsedFallback: false);
                }

                logger.LogWarning("User LLM {Provider} failed, fallback to Cursor: {Msg}",
                    creds.Provider, userResult.Message);
            }
        }

        var cursorText = await ReplyViaCursorAsync(studentId, userId > 0 ? userId : null, prompt, images, ct);
        if (!string.IsNullOrWhiteSpace(cursorText))
        {
            logger.LogInformation("Tutor reply via Cursor{Mode}", userAttempted ? " fallback" : " (platform default)");
            return new TutorLlmResult(cursorText, LlmProviderCatalog.Cursor, UsedFallback: userAttempted);
        }

        logger.LogWarning("Tutor reply via heuristic (personal LLM and Cursor both unavailable)");
        return new TutorLlmResult(
            HeuristicReply(context, userMessage),
            LlmProviderCatalog.Heuristic,
            UsedFallback: true);
    }

    private async Task<long> ResolveUserIdAsync(long studentId, CancellationToken ct)
    {
        var rows = await db.Queryable<Student>()
            .Where(s => s.Id == studentId)
            .Select(s => s.UserId)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count == 0 ? 0 : rows[0];
    }

    private async Task<List<(string MimeType, string Base64Data)>?> LoadDiagramImagesAsync(
        TutorContext context,
        CancellationToken ct)
    {
        if (context.HomeworkImageOssKeys is not { Count: > 0 })
            return null;
        if (!AnalysisJsonParser.LooksLikeDiagramQuestion(context.Stem))
            return null;

        var material = await imageStore.LoadMaterialAsync(context.HomeworkImageOssKeys, ct);
        return material.Images
            .Select(x => (x.MimeType, x.Base64Data))
            .ToList();
    }

    private async Task<string?> ReplyViaCursorAsync(
        long studentId,
        long? userId,
        string prompt,
        List<(string MimeType, string Base64Data)>? images,
        CancellationToken ct)
    {
        var cfg = options.Value;
        var primaryModel = string.IsNullOrWhiteSpace(cfg.ModelId) ? "default" : cfg.ModelId.Trim();
        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.ApiKey))
        {
            logger.LogWarning("Cursor disabled or ApiKey missing");
            return null;
        }

        // 命名模型失败时再试 default（与作业分析一致）
        var models = new List<string> { primaryModel };
        if (!string.Equals(primaryModel, "default", StringComparison.OrdinalIgnoreCase))
            models.Add("default");

        foreach (var modelId in models)
        {
            var text = await ReplyViaCursorOnceAsync(studentId, userId, prompt, images, modelId, ct);
            if (!string.IsNullOrWhiteSpace(text))
                return text;
        }

        return null;
    }

    private async Task<string?> ReplyViaCursorOnceAsync(
        long studentId,
        long? userId,
        string prompt,
        List<(string MimeType, string Base64Data)>? images,
        string modelId,
        CancellationToken ct)
    {
        var cfg = options.Value;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string? externalId = null;
        try
        {
            object[]? cursorImages = null;
            if (images is { Count: > 0 })
            {
                cursorImages = images
                    .Select(x => (object)new { data = x.Base64Data, mimeType = x.MimeType })
                    .ToArray();
            }

            object createBody = cursorImages is { Length: > 0 }
                ? new
                {
                    name = $"tutor-{Guid.NewGuid():N}"[..24],
                    prompt = new { text = prompt, images = cursorImages },
                    model = new { id = modelId }
                }
                : new
                {
                    name = $"tutor-{Guid.NewGuid():N}"[..24],
                    prompt = new { text = prompt },
                    model = new { id = modelId }
                };

            using var createRequest = new HttpRequestMessage(HttpMethod.Post, $"{cfg.BaseUrl.TrimEnd('/')}/v1/agents")
            {
                Content = JsonContent.Create(createBody, options: JsonOptions)
            };
            createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);

            using var createResponse = await http.SendAsync(createRequest, ct);
            var createRaw = await createResponse.Content.ReadAsStringAsync(ct);
            if (!createResponse.IsSuccessStatusCode)
            {
                logger.LogWarning("Cursor tutor create failed model={Model} {Status}: {Body}",
                    modelId, (int)createResponse.StatusCode, createRaw);
                sw.Stop();
                await LogCursorAsync(studentId, userId, modelId, false, (int)sw.ElapsedMilliseconds,
                    $"create HTTP {(int)createResponse.StatusCode}", null, ct);
                return null;
            }

            var createPayload = JsonSerializer.Deserialize<CursorCreateResponse>(createRaw, JsonOptions)
                ?? throw new InvalidOperationException("Cursor create response empty");
            var agentId = createPayload.Agent?.Id ?? throw new InvalidOperationException("missing agent.id");
            var runId = createPayload.Run?.Id ?? throw new InvalidOperationException("missing run.id");
            externalId = $"{agentId}/{runId}";

            var timeout = cfg.TutorTimeoutSeconds > 0 ? cfg.TutorTimeoutSeconds : Math.Min(cfg.TimeoutSeconds, 90);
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
                if (!runResponse.IsSuccessStatusCode)
                {
                    logger.LogWarning("Cursor tutor poll failed {Status}: {Body}", (int)runResponse.StatusCode, runRaw);
                    continue;
                }

                var runPayload = JsonSerializer.Deserialize<CursorRunResponse>(runRaw, JsonOptions);
                var status = runPayload?.Status?.ToUpperInvariant();
                logger.LogInformation("Cursor tutor run {RunId} model={Model} status={Status}", runId, modelId, status);

                switch (status)
                {
                    case "FINISHED":
                    {
                        var text = CleanTutorResult(runPayload?.Result);
                        sw.Stop();
                        await LogCursorAsync(studentId, userId, modelId, !string.IsNullOrWhiteSpace(text),
                            (int)sw.ElapsedMilliseconds,
                            string.IsNullOrWhiteSpace(text) ? "empty result" : null, externalId, ct);
                        return text;
                    }
                    case "ERROR":
                    case "CANCELLED":
                    case "EXPIRED":
                        logger.LogWarning("Cursor tutor run failed model={Model}: {Status}", modelId, status);
                        sw.Stop();
                        await LogCursorAsync(studentId, userId, modelId, false, (int)sw.ElapsedMilliseconds,
                            status, externalId, ct);
                        return null;
                }
            }

            logger.LogWarning("Cursor tutor timed out model={Model} after {Seconds}s", modelId, timeout);
            sw.Stop();
            await LogCursorAsync(studentId, userId, modelId, false, (int)sw.ElapsedMilliseconds,
                $"timeout {timeout}s", externalId, ct);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Cursor tutor exception model={Model}", modelId);
            sw.Stop();
            await LogCursorAsync(studentId, userId, modelId, false, (int)sw.ElapsedMilliseconds,
                ex.Message, externalId, ct);
            return null;
        }
    }

    private Task LogCursorAsync(
        long studentId,
        long? userId,
        string modelId,
        bool success,
        int latencyMs,
        string? error,
        string? externalId,
        CancellationToken ct) =>
        usageLogger.LogAsync(new LlmUsageEvent(
            Feature: LlmUsageFeatures.TutorChat,
            Provider: LlmProviderCatalog.Cursor,
            Model: modelId,
            LatencyMs: latencyMs,
            Success: success,
            ErrorMessage: error,
            UserId: userId,
            StudentId: studentId,
            ExternalId: externalId), ct);

    private static string? CleanTutorResult(string? result)
    {
        if (string.IsNullOrWhiteSpace(result)) return null;
        var t = result.Trim();
        if (t.StartsWith("```", StringComparison.Ordinal))
        {
            var lines = t.Split('\n');
            t = string.Join('\n', lines.Skip(1).TakeWhile(l => !l.TrimStart().StartsWith("```", StringComparison.Ordinal))).Trim();
        }
        return t;
    }

    internal static string HeuristicReply(TutorContext ctx, string userMessage)
    {
        var msg = userMessage.Trim();
        if (ContainsAny(msg, "不懂", "不会", "还是不"))
            return "没关系，我们慢慢来。你先看题目：它在问什么？用自己的话说一遍。";

        if (ContainsAny(msg, "提示", "提点", "hint"))
            return "先别急着算结果。想想：这道题最关键的一步是什么？如果是分数，是不是要先通分？";

        if (ContainsAny(msg, "答案", "直接", "结果"))
            return "我先不直接告诉你最后答案。你先写出你认为的第一步，我们一起看对不对。";

        if (ContainsAny(msg, "通分"))
            return "很好！通分就是找到公分母。你觉得这道题里分母的最小公倍数是多少？";

        if (AnalysisJsonParser.LooksLikeDiagramQuestion(ctx.Stem))
            return "先看图：阴影在哪里？图上标了哪些长度或角度？用自己的话说一遍。";

        if (!string.IsNullOrWhiteSpace(ctx.StudentAnswer))
            return $"我看到你的作答是「{ctx.StudentAnswer}」。你觉得第一步应该先做什么？";

        return "好问题！你先说说：这道题给了哪些条件，最后要求什么？";
    }

    private static bool ContainsAny(string msg, params string[] keys) =>
        keys.Any(k => msg.Contains(k, StringComparison.OrdinalIgnoreCase));

    private sealed class CursorCreateResponse
    {
        public CursorAgentRef? Agent { get; set; }
        public CursorRunRef? Run { get; set; }
    }

    private sealed class CursorAgentRef
    {
        public string? Id { get; set; }
    }

    private sealed class CursorRunRef
    {
        public string? Id { get; set; }
    }

    private sealed class CursorRunResponse
    {
        public string? Status { get; set; }
        public string? Result { get; set; }
    }
}
