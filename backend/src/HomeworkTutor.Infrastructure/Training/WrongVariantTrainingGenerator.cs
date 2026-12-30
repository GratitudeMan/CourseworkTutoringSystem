using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using HomeworkTutor.Application.Llm;
using HomeworkTutor.Application.Training;
using HomeworkTutor.Infrastructure.Analysis;
using HomeworkTutor.Infrastructure.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeworkTutor.Infrastructure.Training;

/// <summary>
/// 变式题：优先个人大模型（纯文本），失败再回退 Cursor Cloud Agents。
/// </summary>
public sealed partial class WrongVariantTrainingGenerator(
    HttpClient http,
    IOptions<CursorOptions> options,
    IPersonalLlmGateway personalLlm,
    ILlmUsageLogger usageLogger,
    ILogger<WrongVariantTrainingGenerator> logger) : IWrongVariantTrainingGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<IReadOnlyList<GeneratedVariantDto>> GenerateAsync(
        byte grade,
        string subject,
        IReadOnlyList<WrongSeedDto> seeds,
        CancellationToken ct,
        long studentId = 0)
    {
        if (seeds.Count == 0)
            return Array.Empty<GeneratedVariantDto>();

        var cfg = options.Value;
        var modelId = string.IsNullOrWhiteSpace(cfg.ModelId) ? "default" : cfg.ModelId;
        var prompt = BuildPrompt(grade, subject, seeds);

        var personal = await personalLlm.TryCompleteAsync(
            null,
            studentId > 0 ? studentId : null,
            LlmUsageFeatures.VariantGen,
            "你是小学数学靶向训练出题助手。只输出合法 JSON，不要 markdown。",
            prompt,
            images: null,
            forceImages: false,
            temperature: 0.3,
            maxTokens: 4096,
            timeoutSeconds: Math.Clamp(cfg.TimeoutSeconds > 0 ? cfg.TimeoutSeconds : 180, 60, 300),
            null,
            null,
            ct);
        if (personal is { Ok: true } && !string.IsNullOrWhiteSpace(personal.Content))
        {
            var parsed = ParseVariants(personal.Content, seeds, tolerateCloseNumbers: false);
            if (parsed.Count == 0)
                parsed = ParseVariants(personal.Content, seeds, tolerateCloseNumbers: true);
            if (parsed.Count > 0)
            {
                logger.LogInformation("变式题使用个人模型 {Provider}/{Model}", personal.Provider, personal.Model);
                return parsed;
            }

            logger.LogWarning("个人模型变式题解析失败，回退 Cursor");
        }

        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.ApiKey))
        {
            var soft = SoftRewriteVariants(seeds);
            if (soft.Count > 0) return soft;
            throw new InvalidOperationException("变式题生成需要配置个人大模型或 Cursor ApiKey");
        }

        var createBody = new
        {
            name = $"train-var-{Guid.NewGuid():N}"[..28],
            prompt = new { text = prompt },
            model = new { id = modelId }
        };

        var sw = Stopwatch.StartNew();
        string? externalId = null;
        var usageLogged = false;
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
                logger.LogError("变式题 Cursor 创建失败 {Status}: {Body}", (int)createResponse.StatusCode, Truncate(createRaw));
                throw new InvalidOperationException("变式题生成失败，请稍后重试");
            }

            var createPayload = JsonSerializer.Deserialize<CursorCreateResponse>(createRaw, JsonOptions)
                                ?? throw new InvalidOperationException("变式题生成响应为空");
            var agentId = createPayload.Agent?.Id ?? throw new InvalidOperationException("缺少 agent.id");
            var runId = createPayload.Run?.Id ?? throw new InvalidOperationException("缺少 run.id");
            externalId = $"{agentId}/{runId}";

            var timeout = Math.Clamp(cfg.TimeoutSeconds > 0 ? cfg.TimeoutSeconds : 180, 60, 300);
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
                    logger.LogWarning("变式题轮询失败 {Status}", (int)runResponse.StatusCode);
                    continue;
                }

                var runPayload = JsonSerializer.Deserialize<CursorRunResponse>(runRaw, JsonOptions);
                var status = runPayload?.Status?.ToUpperInvariant();
                logger.LogInformation("变式题 run {RunId} status={Status}", runId, status);

                switch (status)
                {
                    case "FINISHED":
                    {
                        var raw = runPayload?.Result;
                        var parsed = ParseVariants(raw, seeds, tolerateCloseNumbers: false);
                        if (parsed.Count == 0)
                        {
                            logger.LogWarning(
                                "变式题严格解析为空，尝试放宽数字重叠过滤 preview={Preview}",
                                Truncate(raw));
                            parsed = ParseVariants(raw, seeds, tolerateCloseNumbers: true);
                        }

                        if (parsed.Count == 0)
                        {
                            logger.LogWarning("变式题 LLM 结果不可用，改用软改写回退 seedCount={Count}", seeds.Count);
                            parsed = SoftRewriteVariants(seeds);
                        }

                        if (parsed.Count == 0)
                            throw new InvalidOperationException("变式题结果为空，请重试");

                        sw.Stop();
                        await usageLogger.LogAsync(new LlmUsageEvent(
                            Feature: LlmUsageFeatures.VariantGen,
                            Provider: "cursor",
                            Model: modelId,
                            LatencyMs: (int)sw.ElapsedMilliseconds,
                            Success: true,
                            StudentId: studentId > 0 ? studentId : null,
                            ExternalId: externalId), ct);
                        usageLogged = true;
                        return parsed;
                    }
                    case "ERROR":
                    case "CANCELLED":
                    case "EXPIRED":
                        throw new InvalidOperationException($"变式题生成中断（{status}）");
                }
            }

            throw new InvalidOperationException("变式题生成超时，请重试");
        }
        catch (Exception ex)
        {
            if (sw.IsRunning) sw.Stop();
            if (!usageLogged)
            {
                await usageLogger.LogAsync(new LlmUsageEvent(
                    Feature: LlmUsageFeatures.VariantGen,
                    Provider: "cursor",
                    Model: modelId,
                    LatencyMs: (int)sw.ElapsedMilliseconds,
                    Success: false,
                    ErrorMessage: Truncate(ex.Message),
                    StudentId: studentId > 0 ? studentId : null,
                    ExternalId: externalId), ct);
            }
            throw;
        }
    }

    private static string BuildPrompt(byte grade, string subject, IReadOnlyList<WrongSeedDto> seeds)
    {
        var sb = new StringBuilder();
        sb.AppendLine("你是小学数学靶向训练出题助手。根据错题种子生成「变式巩固题」。");
        sb.AppendLine($"年级：{grade} 学科：{subject}");
        sb.AppendLine();
        sb.AppendLine("【硬性要求】");
        sb.AppendLine("1. 为每条种子生成恰好 1 道变式题，sourceIndex 与种子一致。");
        sb.AppendLine("2. 变式题考察点与原题相同；先看 skillProfile（技能画像），再看 errorType。");
        sb.AppendLine("3. 【难度对齐 — 极重要】变式难度、思维层级必须与原题同级：");
        sb.AppendLine("   - skillProfile=pattern_extension（规律/拓展）：必须仍是「重复数字 / 10^n 转化 / 完全平方」类题，");
        sb.AppendLine("     可改位数或数字（如 12 个 3 → 8 个 9、11 个 6 的平方等）；");
        sb.AppendLine("     严禁改成 23×47、125×8 这类普通两位数/三位数竖式或口算。");
        sb.AppendLine("   - skillProfile=algebraic：保留设元与公式变形，只改参数。");
        sb.AppendLine("   - skillProfile=basic_calc：才允许做同类四则换数。");
        sb.AppendLine("4. 必须更换原题中的具体数字；禁止照抄原数字序列。");
        sb.AppendLine("5. 题型 questionType 与种子一致（1选择 2填空 3计算 4应用）；选择题必须给 A/B/C/D options。");
        sb.AppendLine("   注意：questionType=3 也可能是拓展计算，不等于「简单口算」。");
        sb.AppendLine("6. standardAnswer 必须是该变式的正确结果（可同时给代数式与具体数，若原题如此）；");
        sb.AppendLine("   explanation 说明所用规律/方法，1～3 句。");
        sb.AppendLine("7. 若种子含「如图」或【图形】描述：变式题干保留「如图」即可；示意图由系统复用原图。");
        sb.AppendLine("8. 只输出 JSON，不要 markdown，不要解释。");
        sb.AppendLine();
        sb.AppendLine("【错题种子】");
        for (var i = 0; i < seeds.Count; i++)
        {
            var s = seeds[i];
            var profile = VariantSkillClassifier.Classify(s);
            sb.AppendLine($"--- seed sourceIndex={s.SourceIndex} ---");
            sb.AppendLine($"questionType={s.QuestionType} errorType={s.ErrorType}({s.ErrorTypeName})");
            sb.AppendLine($"skillProfile={profile}");
            sb.AppendLine($"skillHint: {VariantSkillClassifier.DescribeForPrompt(profile)}");
            sb.AppendLine($"stem: {s.Stem}");
            if (!string.IsNullOrWhiteSpace(s.StudentAnswer))
                sb.AppendLine($"studentAnswer: {s.StudentAnswer}");
            if (!string.IsNullOrWhiteSpace(s.StandardAnswer))
                sb.AppendLine($"standardAnswer(原题): {s.StandardAnswer}");
            if (!string.IsNullOrWhiteSpace(s.DiagnosisSummary))
                sb.AppendLine($"diagnosis: {s.DiagnosisSummary}");
        }

        sb.AppendLine();
        sb.AppendLine("JSON 格式：");
        sb.AppendLine("""
            {
              "variants": [
                {
                  "sourceIndex": 0,
                  "questionType": 3,
                  "errorType": 2,
                  "stem": "变式题干（与原题同难度的规律/拓展，数字已更换）",
                  "options": null,
                  "standardAnswer": "正确答案（可含代数式）",
                  "explanation": "点明所用规律，勿只写算错了"
                }
              ]
            }
            """);
        sb.AppendLine("非选择题 options 填 null 或不写。");
        return sb.ToString();
    }

    private List<GeneratedVariantDto> ParseVariants(
        string? result,
        IReadOnlyList<WrongSeedDto> seeds,
        bool tolerateCloseNumbers)
    {
        var text = result?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(text))
            return [];

        string json;
        try
        {
            json = AnalysisJsonParser.ExtractJson(text);
        }
        catch
        {
            logger.LogWarning("变式题无法提取 JSON: {Preview}", Truncate(text));
            return [];
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("variants", out var arr)
            || arr.ValueKind != JsonValueKind.Array)
            return [];

        var byIndex = seeds.ToDictionary(s => s.SourceIndex);
        var list = new List<GeneratedVariantDto>();
        foreach (var el in arr.EnumerateArray())
        {
            var sourceIndex = el.TryGetProperty("sourceIndex", out var si) && si.TryGetInt32(out var six)
                ? six
                : -1;
            if (!byIndex.TryGetValue(sourceIndex, out var seed))
                continue;

            var stem = el.TryGetProperty("stem", out var st) ? st.GetString()?.Trim() : null;
            var answer = el.TryGetProperty("standardAnswer", out var sa) ? sa.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(stem) || string.IsNullOrWhiteSpace(answer))
                continue;

            if (!tolerateCloseNumbers && SharesTooManyNumbers(seed.Stem, stem))
            {
                logger.LogWarning(
                    "变式题数字与原题过于接近，丢弃 sourceIndex={Index}",
                    sourceIndex);
                continue;
            }

            if (tolerateCloseNumbers && SharesTooManyNumbers(seed.Stem, stem))
            {
                var rewritten = SoftRewriteStem(stem);
                if (!string.IsNullOrWhiteSpace(rewritten) && rewritten != stem)
                {
                    logger.LogInformation("变式题数字过近，已软改写 sourceIndex={Index}", sourceIndex);
                    stem = rewritten;
                }
            }

            var qType = el.TryGetProperty("questionType", out var qt) && qt.TryGetByte(out var qtb)
                ? qtb
                : seed.QuestionType;
            if (qType is < 1 or > 4)
                qType = seed.QuestionType is >= 1 and <= 4 ? seed.QuestionType : (byte)3;
            if (qType == 5) qType = 4;

            var err = el.TryGetProperty("errorType", out var et) && et.TryGetByte(out var etb)
                ? etb
                : seed.ErrorType;

            string? optionsJson = null;
            if (el.TryGetProperty("options", out var opt) && opt.ValueKind == JsonValueKind.Array)
            {
                var opts = new List<object>();
                foreach (var o in opt.EnumerateArray())
                {
                    var key = o.TryGetProperty("key", out var k) ? k.GetString() : null;
                    var textOpt = o.TryGetProperty("text", out var t) ? t.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(key) && textOpt is not null)
                        opts.Add(new { key, text = textOpt });
                }

                if (opts.Count > 0)
                    optionsJson = JsonSerializer.Serialize(opts, JsonOptions);
            }

            var explanation = el.TryGetProperty("explanation", out var ex) ? ex.GetString() : null;

            list.Add(new GeneratedVariantDto(
                sourceIndex,
                qType,
                err,
                stem!,
                optionsJson,
                answer!,
                explanation));
        }

        // 按种子顺序对齐，缺的跳过
        return seeds
            .Select(s => list.FirstOrDefault(v => v.SourceIndex == s.SourceIndex))
            .Where(v => v is not null)
            .Cast<GeneratedVariantDto>()
            .ToList();
    }

    /// <summary>若变式仍复用原题大部分数字，视为不合格。</summary>
    private static bool SharesTooManyNumbers(string original, string variant)
    {
        var a = ExtractNumbers(original);
        var b = ExtractNumbers(variant);
        if (a.Count == 0 || b.Count == 0) return false;
        // 题干几乎全文相同才算不过
        if (string.Equals(original.Trim(), variant.Trim(), StringComparison.Ordinal))
            return true;
        var overlap = a.Intersect(b).Count();
        // 更严：重叠达到 80% 且至少 3 个相同数字
        return overlap >= 3 && overlap * 5 >= a.Count * 4;
    }

    private List<GeneratedVariantDto> SoftRewriteVariants(IReadOnlyList<WrongSeedDto> seeds)
    {
        var list = new List<GeneratedVariantDto>();
        foreach (var seed in seeds)
        {
            var profile = VariantSkillClassifier.Classify(seed);
            // 规律/拓展/代数：软改写无法保证答案正确，宁缺勿滥（应交由 LLM 出同难度题）
            if (profile is VariantSkillClassifier.PatternExtension
                or VariantSkillClassifier.Algebraic
                or VariantSkillClassifier.Geometry
                or VariantSkillClassifier.WordProblem)
            {
                logger.LogInformation(
                    "跳过软改写回退 profile={Profile} qId={QuestionId}",
                    profile, seed.QuestionId);
                continue;
            }

            var stem = SoftRewriteStem(seed.Stem);
            if (string.IsNullOrWhiteSpace(stem) || stem == seed.Stem.Trim())
                continue;
            list.Add(new GeneratedVariantDto(
                seed.SourceIndex,
                seed.QuestionType is >= 1 and <= 4 ? seed.QuestionType : (byte)3,
                seed.ErrorType,
                stem,
                null,
                string.IsNullOrWhiteSpace(seed.StandardAnswer) ? "见解析" : seed.StandardAnswer.Trim(),
                $"针对「{seed.ErrorTypeName}」的巩固变式（系统软改写）。"));
        }

        return list;
    }

    private static string SoftRewriteStem(string stem)
    {
        if (string.IsNullOrWhiteSpace(stem)) return stem;
        var i = 0;
        return NumberRegex().Replace(stem.Trim(), m =>
        {
            i++;
            // 跳过过小序号感数字，改第 1/2 个实质数字
            if (!decimal.TryParse(m.Value, out var v)) return m.Value;
            if (v is 1 or 2 && i <= 2) return m.Value;
            var nv = MorphNumber(v);
            return nv == (long)nv
                ? ((long)nv).ToString()
                : nv.ToString("0.##");
        });
    }

    private static decimal MorphNumber(decimal v)
    {
        var rng = Random.Shared;
        if (v == 0) return rng.Next(2, 9);
        var iv = (int)Math.Round(Math.Abs(v));
        if (iv is >= 1 and <= 30)
        {
            int n;
            do { n = rng.Next(2, 31); } while (n == iv);
            return n;
        }

        var delta = Math.Max(3, iv / 4);
        int candidate;
        do { candidate = iv + rng.Next(-delta, delta + 1); } while (candidate == iv || candidate <= 0);
        return candidate;
    }

    private static List<string> ExtractNumbers(string text)
    {
        return NumberRegex().Matches(text)
            .Select(m => m.Value)
            .Where(v => v is not "1" and not "2") // 题号/选项序常见，忽略
            .Distinct()
            .ToList();
    }

    private static string Truncate(string? s, int n = 240)
    {
        s = s?.Trim() ?? "";
        return s.Length <= n ? s : s[..n] + "…";
    }

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex NumberRegex();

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
