using System.Text.Json;
using System.Text.RegularExpressions;
using HomeworkTutor.Application.Homework;

namespace HomeworkTutor.Infrastructure.Analysis;

internal static partial class AnalysisJsonParser
{
    private const decimal UncertainJudgeThreshold = 0.65m;

    internal static HomeworkAnalysisResult ParseQuestions(string rawText, string provider, string defaultContentFormat)
    {
        var json = ExtractJson(rawText);
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("questions", out var questionsElement)
            || questionsElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Cursor 返回 JSON 缺少 questions 数组");
        }

        var rootContentFormat = ReadString(doc.RootElement, "solutionContentFormat");
        var contentFormat = string.IsNullOrWhiteSpace(rootContentFormat)
            ? defaultContentFormat
            : rootContentFormat;

        var questions = new List<AnalyzedQuestionDto>();
        var index = 0;
        foreach (var item in questionsElement.EnumerateArray())
        {
            index++;
            IReadOnlyList<SolutionStepDto>? solutionSteps = null;
            if (item.TryGetProperty("solutionSteps", out var stepsElement) && stepsElement.ValueKind == JsonValueKind.Array)
            {
                solutionSteps = stepsElement.EnumerateArray()
                    .Select((step, stepIndex) => new SolutionStepDto(
                        ReadInt32(step, "stepNo") ?? stepIndex + 1,
                        ReadString(step, "title") ?? "",
                        ReadString(step, "content") ?? "",
                        ReadString(step, "formula")))
                    .ToList();
            }

            var questionNo = ReadInt32(item, "questionNo") ?? index;
            var questionType = ReadByte(item, "questionType") ?? 4;
            var isCorrect = ReadBoolean(item, "isCorrect");
            var judgeConfidence = ReadDecimal(item, "judgeConfidence") ?? 0.9m;
            var diagnosisConfidence = ReadDecimal(item, "diagnosisConfidence") ?? 0.85m;
            var diagramDescription = NormalizeDiagram(ReadString(item, "diagramDescription"));
            var stemRaw = ReadString(item, "stem") ?? string.Empty;
            var needsFigure = NeedsVisualFigure(stemRaw, diagramDescription);
            var stem = needsFigure
                ? MergeDiagramIntoStem(stemRaw, diagramDescription)
                : stemRaw.Trim();
            // 仅数形结合/看图题保留 imageRegion；其余文字题一律不配图
            var imageRegion = needsFigure ? ReadImageRegion(item) : null;
            var studentAnswer = ReadString(item, "studentAnswer") ?? string.Empty;
            var standardAnswer = ReadString(item, "standardAnswer") ?? string.Empty;
            var finalFormula = ReadString(item, "solutionFinalFormula");
            var diagnosisSummary = ReadString(item, "diagnosisSummary");
            var errorType = ReadByte(item, "errorType");
            var teacherMark = ReadString(item, "teacherMark");
            var teacherDeduction = ReadInt32(item, "teacherDeduction");
            var studentAnswerConfidence = ReadDecimal(item, "studentAnswerConfidence")
                                          ?? ReadDecimal(item, "answerConfidence");

            // null isCorrect：按错题处理，便于写入错题本与讲解；低置信度标明识图不确定
            var resolvedCorrect = isCorrect ?? false;
            if (isCorrect is null && judgeConfidence < UncertainJudgeThreshold)
            {
                diagnosisSummary = string.IsNullOrWhiteSpace(diagnosisSummary)
                    ? "识图不确定，建议对照原图复核"
                    : $"{diagnosisSummary.Trim()}（识图不确定）";
            }

            var guarded = AnalysisAnswerGuard.Apply(
                resolvedCorrect,
                studentAnswer,
                standardAnswer,
                finalFormula,
                teacherMark,
                teacherDeduction,
                diagnosisSummary,
                judgeConfidence,
                errorType,
                studentAnswerConfidence);

            questions.Add(new AnalyzedQuestionDto(
                QuestionNo: questionNo,
                QuestionType: questionType,
                Stem: stem,
                StudentAnswer: guarded.StudentAnswer,
                StandardAnswer: standardAnswer,
                IsCorrect: guarded.IsCorrect,
                ErrorType: guarded.ErrorType,
                DiagnosisSummary: guarded.DiagnosisSummary,
                SolutionSteps: solutionSteps,
                SolutionExplanation: ReadString(item, "solutionExplanation"),
                SolutionSetup: ReadString(item, "solutionSetup"),
                SolutionFinalFormula: finalFormula,
                SolutionContentFormat: ReadString(item, "solutionContentFormat") ?? contentFormat,
                JudgeConfidence: guarded.JudgeConfidence,
                DiagnosisConfidence: diagnosisConfidence,
                DiagramDescription: needsFigure ? diagramDescription : null,
                ImageRegion: imageRegion));
        }

        if (questions.Count == 0)
            throw new InvalidOperationException("Cursor 返回 questions 为空");

        return new HomeworkAnalysisResult(questions, provider, contentFormat);
    }

    internal static string ExtractJson(string text)
    {
        text = text.Trim();
        if (text.StartsWith('{'))
            return text;

        var fenced = JsonFenceRegex().Match(text);
        if (fenced.Success)
            return fenced.Groups[1].Value.Trim();

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start >= 0 && end > start)
            return text[start..(end + 1)];

        throw new InvalidOperationException("无法从 Cursor 响应中提取 JSON");
    }

    /// <summary>
    /// 是否必须配几何示意图。
    /// 题干提到如图/图中/图形，或模型已给出 diagramDescription，或典型带附图的几何题（△/高/角等）。
    /// 「看图写数」「比一比」等低年级数一数类一律不配图。
    /// </summary>
    internal static bool NeedsVisualFigure(string? stem, string? diagramDescription)
    {
        var diagram = NormalizeDiagram(diagramDescription);
        var text = $"{stem ?? ""}\n{diagram ?? ""}";
        if (string.IsNullOrWhiteSpace(text)) return false;

        // 明确排除：数一数/比多少类（可口算或题干已给符号，配图收益低且易错位）
        if (IsCountCompareStyle(text) && !HasExplicitGeometryFigureCue(text) && diagram is null)
            return false;

        // 模型已描述附图 → 必须切图，且后续要保证图形完整
        if (diagram is not null)
            return true;

        return HasExplicitGeometryFigureCue(text) || HasInlineGeometryFigure(text);
    }

    /// <summary>题干含「如图」类指示，供 UI/切图辅助判断。</summary>
    internal static bool LooksLikeDiagramQuestion(string? stem)
        => NeedsVisualFigure(stem, null);

    private static bool HasExplicitGeometryFigureCue(string text)
    {
        var hasAsShown =
            text.Contains("如图", StringComparison.Ordinal)
            || text.Contains("图中", StringComparison.Ordinal)
            || text.Contains("右图", StringComparison.Ordinal)
            || text.Contains("左图", StringComparison.Ordinal)
            || text.Contains("上图", StringComparison.Ordinal)
            || text.Contains("下图", StringComparison.Ordinal)
            || text.Contains("见下图", StringComparison.Ordinal)
            || text.Contains("示意图", StringComparison.Ordinal)
            || text.Contains("图形", StringComparison.Ordinal);

        if (hasAsShown)
            return true;

        return text.Contains("阴影部分", StringComparison.Ordinal) && HasGeometryCue(text);
    }

    /// <summary>
    /// 未写「如图」但题干已引用几何图形（如 △ABC 的高、∠），卷面通常有附图。
    /// </summary>
    private static bool HasInlineGeometryFigure(string text)
    {
        var hasShapeMark =
            text.Contains('△')
            || text.Contains('∠')
            || text.Contains("三角形", StringComparison.Ordinal)
            || text.Contains("四边形", StringComparison.Ordinal)
            || text.Contains("梯形", StringComparison.Ordinal)
            || text.Contains("平行四边形", StringComparison.Ordinal)
            || text.Contains("长方形", StringComparison.Ordinal)
            || text.Contains("正方形", StringComparison.Ordinal)
            || text.Contains("圆形", StringComparison.Ordinal)
            || text.Contains("扇形", StringComparison.Ordinal)
            || text.Contains("圆", StringComparison.Ordinal);

        if (!hasShapeMark) return false;

        // 需要依赖图意的关系词，避免纯文字「圆的周长公式」误配图
        string[] relationKeys =
        [
            "高", "垂足", "垂直", "直角", "锐角", "钝角", "对角", "邻角", "底边",
            "阴影", "半径", "直径", "圆心", "弧", "弦", "内接", "外接",
            "如图", "图中", "标注", "作高", "垂线"
        ];
        return relationKeys.Any(k => text.Contains(k, StringComparison.Ordinal));
    }

    private static bool IsCountCompareStyle(string text)
    {
        string[] keys =
        [
            "看图写数", "看图列式", "数一数", "比一比", "圈一圈", "涂一涂",
            "同样多", "多几", "少几", "几个十", "几个一"
        ];
        return keys.Any(k => text.Contains(k, StringComparison.Ordinal));
    }

    private static bool HasGeometryCue(string text)
    {
        string[] keys =
        [
            "半径", "直径", "圆心", "圆心角", "扇形", "圆环", "阴影",
            "长方形", "正方形", "三角形", "梯形", "平行四边形",
            "周长", "面积", "表面积", "体积", "圆周角", "弧长",
            "直角三角形", "等腰", "等边"
        ];
        return keys.Any(k => text.Contains(k, StringComparison.Ordinal));
    }

    private static string? NormalizeDiagram(string? diagram)
    {
        if (string.IsNullOrWhiteSpace(diagram)) return null;
        var t = diagram.Trim();
        if (t is "无" or "无图" or "null" or "N/A" or "-") return null;
        return t;
    }

    private static ImageRegionDto? ReadImageRegion(JsonElement item)
    {
        if (!item.TryGetProperty("imageRegion", out var el)
            || el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (el.ValueKind != JsonValueKind.Object)
            return null;

        var x = ReadDouble(el, "x") ?? ReadDouble(el, "left");
        var y = ReadDouble(el, "y") ?? ReadDouble(el, "top");
        var w = ReadDouble(el, "w") ?? ReadDouble(el, "width");
        var h = ReadDouble(el, "h") ?? ReadDouble(el, "height");
        if (x is null || y is null || w is null || h is null)
            return null;
        if (w <= 0.02 || h <= 0.02)
            return null;

        // 允许误给 0–100 百分比
        if (x > 1 || y > 1 || w > 1 || h > 1)
        {
            x /= 100;
            y /= 100;
            w /= 100;
            h /= 100;
        }

        x = Math.Clamp(x.Value, 0, 1);
        y = Math.Clamp(y.Value, 0, 1);
        w = Math.Clamp(w.Value, 0.02, 1 - x.Value);
        h = Math.Clamp(h.Value, 0.02, 1 - y.Value);

        var src = ReadInt32(el, "sourceImageIndex") ?? ReadInt32(el, "imageIndex") ?? 0;
        if (src < 0) src = 0;

        return new ImageRegionDto(src, x.Value, y.Value, w.Value, h.Value);
    }

    private static double? ReadDouble(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var el) || el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var d))
            return d;
        if (el.ValueKind == JsonValueKind.String && double.TryParse(el.GetString(), out var s))
            return s;
        return null;
    }

    private static string MergeDiagramIntoStem(string stem, string? diagramDescription)
    {
        stem = stem.Trim();
        if (string.IsNullOrWhiteSpace(diagramDescription)) return stem;
        if (stem.Contains("【图形】", StringComparison.Ordinal)) return stem;
        if (string.IsNullOrWhiteSpace(stem)) return $"【图形】{diagramDescription}";
        return $"{stem}\n【图形】{diagramDescription}";
    }

    private static string? ReadString(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var el) || el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        return el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
    }

    private static bool? ReadBoolean(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var el) || el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (el.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return el.GetBoolean();
        if (el.ValueKind == JsonValueKind.String
            && bool.TryParse(el.GetString(), out var parsed))
            return parsed;
        return null;
    }

    private static int? ReadInt32(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var el) || el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n))
            return n;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var s))
            return s;
        return null;
    }

    private static byte? ReadByte(JsonElement parent, string name)
    {
        var n = ReadInt32(parent, name);
        if (n is null) return null;
        if (n < 0 || n > 255) return null;
        return (byte)n;
    }

    private static decimal? ReadDecimal(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var el) || el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var d))
            return d;
        if (el.ValueKind == JsonValueKind.String && decimal.TryParse(el.GetString(), out var s))
            return s;
        return null;
    }

    [GeneratedRegex(@"```json\s*([\s\S]*?)```", RegexOptions.IgnoreCase)]
    private static partial Regex JsonFenceRegex();
}
