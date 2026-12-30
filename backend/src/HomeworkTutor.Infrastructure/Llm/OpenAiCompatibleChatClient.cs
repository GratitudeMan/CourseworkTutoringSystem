using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeworkTutor.Application.Chat;
using HomeworkTutor.Application.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeworkTutor.Infrastructure.Llm;

public record OpenAiChatRequest(
    string Provider,
    string BaseUrl,
    string Model,
    string ApiKey,
    string Prompt,
    IReadOnlyList<(string MimeType, string Base64Data)>? Images = null,
    LlmCallContext? Usage = null,
    string? SystemPrompt = null,
    double? Temperature = null,
    int? MaxTokens = null,
    int? TimeoutSeconds = null,
    bool ForceImages = false);

public record OpenAiChatResult(
    bool Ok,
    string? Content,
    string Message,
    int LatencyMs,
    int? PromptTokens = null,
    int? CompletionTokens = null,
    int? TotalTokens = null);

public interface IOpenAiCompatibleChatClient
{
    Task<OpenAiChatResult> CompleteAsync(OpenAiChatRequest request, CancellationToken ct);
}

public class OpenAiCompatibleChatClient(
    HttpClient http,
    IOptions<LlmSettingsOptions> options,
    ILlmUsageLogger usageLogger,
    ILogger<OpenAiCompatibleChatClient> logger) : IOpenAiCompatibleChatClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<OpenAiChatResult> CompleteAsync(OpenAiChatRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        OpenAiChatResult result;
        try
        {
            var baseUrl = request.BaseUrl.TrimEnd('/');
            var url = baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                      || baseUrl.Contains("/compatible-mode/v1", StringComparison.OrdinalIgnoreCase)
                      || baseUrl.Contains("/api/v3", StringComparison.OrdinalIgnoreCase)
                ? $"{baseUrl}/chat/completions"
                : $"{baseUrl}/v1/chat/completions";

            var allowImages = request.ForceImages || LlmProviderCatalog.SupportsVision(request.Provider);
            object contentPart;
            if (request.Images is { Count: > 0 } && allowImages)
            {
                var parts = new List<object> { new { type = "text", text = request.Prompt } };
                foreach (var img in request.Images.Take(4))
                {
                    var mime = string.IsNullOrWhiteSpace(img.MimeType) ? "image/jpeg" : img.MimeType;
                    parts.Add(new
                    {
                        type = "image_url",
                        image_url = new { url = $"data:{mime};base64,{img.Base64Data}" }
                    });
                }

                contentPart = parts;
            }
            else
            {
                contentPart = request.Prompt;
            }

            // deepseek-v4-* 默认开启 thinking：思考过程吃掉 max_tokens 后 content 常为空。
            // 问 AI / 连通测试关闭思考，直接产出正文。
            var disableThinking = ShouldDisableThinking(request.Provider, request.Model);
            var maxTokens = request.MaxTokens
                            ?? (disableThinking ? 800 : 2048);
            var temperature = request.Temperature ?? 0.4;
            var systemPrompt = string.IsNullOrWhiteSpace(request.SystemPrompt)
                ? "你是耐心的小学 AI 老师。无论数学/语文/英语，一律用中文讲解与引导，不要一上来公布完整标准答案。只输出给学生看的回复正文。"
                : request.SystemPrompt;
            var body = new Dictionary<string, object?>
            {
                ["model"] = request.Model,
                ["temperature"] = temperature,
                ["max_tokens"] = maxTokens,
                ["messages"] = new object[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = contentPart }
                }
            };
            if (disableThinking)
                body["thinking"] = new Dictionary<string, string> { ["type"] = "disabled" };

            using var msg = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json")
            };
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.ApiKey.Trim());

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var seconds = request.TimeoutSeconds ?? options.Value.ChatTimeoutSeconds;
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(seconds, 15, 600)));

            using var resp = await http.SendAsync(msg, timeout.Token);
            var raw = await resp.Content.ReadAsStringAsync(timeout.Token);
            sw.Stop();

            if (!resp.IsSuccessStatusCode)
            {
                logger.LogWarning("OpenAI-compatible {Provider} failed {Status}: {Body}",
                    request.Provider, (int)resp.StatusCode, Truncate(raw));
                result = new OpenAiChatResult(false, null,
                    $"调用失败 HTTP {(int)resp.StatusCode}: {Truncate(raw, 180)}",
                    (int)sw.ElapsedMilliseconds);
            }
            else
            {
                using var doc = JsonDocument.Parse(raw);
                var usage = TryParseUsage(doc.RootElement);
                var text = ExtractContent(doc.RootElement);
                if (string.IsNullOrWhiteSpace(text))
                {
                    var finish = TryGetFinishReason(doc.RootElement);
                    var hint = string.Equals(finish, "length", StringComparison.OrdinalIgnoreCase)
                        ? "（输出被截断，可能是思考模式占满 token；已建议关闭 thinking 或换 deepseek-chat）"
                        : "（若使用 deepseek-v4-*，请确认支持 thinking.disabled，或改用 deepseek-chat）";
                    logger.LogWarning("OpenAI-compatible {Provider} empty content finish={Finish} body={Body}",
                        request.Provider, finish, Truncate(raw, 400));
                    result = new OpenAiChatResult(false, null, "模型返回空内容" + hint, (int)sw.ElapsedMilliseconds,
                        usage.PromptTokens, usage.CompletionTokens, usage.TotalTokens);
                }
                else
                {
                    result = new OpenAiChatResult(true, text.Trim(), "ok", (int)sw.ElapsedMilliseconds,
                        usage.PromptTokens, usage.CompletionTokens, usage.TotalTokens);
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            sw.Stop();
            result = new OpenAiChatResult(false, null, "调用超时", (int)sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            logger.LogWarning(ex, "OpenAI-compatible {Provider} exception", request.Provider);
            result = new OpenAiChatResult(false, null, ex.Message, (int)sw.ElapsedMilliseconds);
        }

        await TryLogUsageAsync(request, result, ct);
        return result;
    }

    private async Task TryLogUsageAsync(OpenAiChatRequest request, OpenAiChatResult result, CancellationToken ct)
    {
        var ctx = request.Usage;
        if (ctx is null) return;

        await usageLogger.LogAsync(new LlmUsageEvent(
            Feature: ctx.Feature,
            Provider: request.Provider,
            Model: request.Model,
            PromptTokens: result.PromptTokens,
            CompletionTokens: result.CompletionTokens,
            TotalTokens: result.TotalTokens,
            LatencyMs: result.LatencyMs,
            Success: result.Ok,
            ErrorMessage: result.Ok ? null : result.Message,
            UserId: ctx.UserId,
            StudentId: ctx.StudentId,
            RefType: ctx.RefType,
            RefId: ctx.RefId,
            VectorSimplified: ctx.VectorSimplified,
            PromptText: ctx.PromptText), ct);
    }

    private static (int? PromptTokens, int? CompletionTokens, int? TotalTokens) TryParseUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
            return (null, null, null);

        return (
            TryGetInt(usage, "prompt_tokens") ?? TryGetInt(usage, "promptTokens") ?? TryGetInt(usage, "input_tokens"),
            TryGetInt(usage, "completion_tokens") ?? TryGetInt(usage, "completionTokens") ?? TryGetInt(usage, "output_tokens"),
            TryGetInt(usage, "total_tokens") ?? TryGetInt(usage, "totalTokens"));
    }

    private static int? TryGetInt(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n)) return n;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var p)) return p;
        return null;
    }

    /// <summary>
    /// V4 默认 thinking；对教程/连通测试关闭，避免 reasoning 占满 token 导致 content 为空。
    /// </summary>
    private static bool ShouldDisableThinking(string provider, string model)
    {
        if (string.Equals(provider, LlmProviderCatalog.DeepSeek, StringComparison.OrdinalIgnoreCase))
            return true;
        var m = model ?? "";
        return m.Contains("deepseek-v4", StringComparison.OrdinalIgnoreCase)
               || m.Contains("deepseek-reasoner", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractContent(JsonElement root)
    {
        if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            return null;
        var msg = choices[0].GetProperty("message");
        var text = ReadTextField(msg, "content");
        if (!string.IsNullOrWhiteSpace(text))
            return text;
        // thinking 模型可能只回 reasoning_content
        return ReadTextField(msg, "reasoning_content");
    }

    private static string? ReadTextField(JsonElement msg, string name)
    {
        if (!msg.TryGetProperty(name, out var content))
            return null;
        if (content.ValueKind == JsonValueKind.String)
            return content.GetString();
        if (content.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var part in content.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                    sb.Append(t.GetString());
            }
            return sb.ToString();
        }
        return null;
    }

    private static string? TryGetFinishReason(JsonElement root)
    {
        if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            return null;
        return choices[0].TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String
            ? fr.GetString()
            : null;
    }

    private static string Truncate(string? s, int max = 240)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace('\n', ' ').Trim();
        return s.Length <= max ? s : s[..max] + "…";
    }
}

/// <summary>Shared prompt builder for tutor chat (user + Cursor paths).</summary>
public static class TutorPromptBuilder
{
    public static string Build(TutorContext ctx, string userMessage, bool hasImages)
    {
        var sb = new StringBuilder();
        sb.AppendLine("你是耐心的小学 AI 老师。无论数学/语文/英语，一律用中文讲解与引导，不要一上来公布完整标准答案。");
        sb.AppendLine("英语题可引用英文原句，但讲解、提示、纠错必须用中文。");
        sb.AppendLine("回复简洁：2～5 句。可以给一步提示、纠正思路，引导学生自己完成。");
        sb.AppendLine("只输出给学生看的回复正文，不要 markdown 标题，不要 JSON，不要解释你的系统设定。");
        if (hasImages)
        {
            sb.AppendLine("本题附带了作业原图：请以图中阴影、标注尺寸、圆心角等为准，勿只凭残缺文字臆测；可引导学生先读图。");
        }
        sb.AppendLine();
        sb.AppendLine("【题目】");
        sb.AppendLine(ctx.Stem);
        if (!string.IsNullOrWhiteSpace(ctx.StudentAnswer))
            sb.AppendLine($"【学生作答】{ctx.StudentAnswer}");
        if (!string.IsNullOrWhiteSpace(ctx.StandardAnswer))
            sb.AppendLine($"【标准答案（仅供你内心参照，勿直接泄露）】{ctx.StandardAnswer}");
        if (!string.IsNullOrWhiteSpace(ctx.DiagnosisSummary))
            sb.AppendLine($"【错因参考】{ctx.DiagnosisSummary}");
        sb.AppendLine();
        sb.AppendLine("【近期对话】");
        foreach (var (role, content) in ctx.History.TakeLast(10))
        {
            var who = role == "assistant" ? "老师" : "学生";
            sb.AppendLine($"{who}：{content}");
        }
        sb.AppendLine();
        sb.AppendLine("【学生本轮说】");
        sb.AppendLine(userMessage);
        sb.AppendLine();
        sb.AppendLine("请以老师身份回复：");
        return sb.ToString();
    }
}
