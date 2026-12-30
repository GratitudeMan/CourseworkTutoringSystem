using System.Text.RegularExpressions;

namespace HomeworkTutor.Infrastructure.Analysis;

/// <summary>
/// 纠正模型把正解/红笔订正当成「学生作答」、或有扣分仍判对的情况；
/// 识别不准时统一为「作答未识别成功」，禁止保留臆测答案。
/// </summary>
internal static partial class AnalysisAnswerGuard
{
    internal const string UnrecognizedAnswer = "作答未识别成功";
    private const decimal LowAnswerConfidence = 0.65m;

    internal readonly record struct GuardResult(
        bool IsCorrect,
        string StudentAnswer,
        string? DiagnosisSummary,
        decimal JudgeConfidence,
        byte? ErrorType);

    internal static GuardResult Apply(
        bool isCorrect,
        string studentAnswer,
        string standardAnswer,
        string? solutionFinalFormula,
        string? teacherMark,
        int? teacherDeduction,
        string? diagnosisSummary,
        decimal judgeConfidence,
        byte? errorType,
        decimal? studentAnswerConfidence = null)
    {
        studentAnswer = (studentAnswer ?? string.Empty).Trim();
        standardAnswer = (standardAnswer ?? string.Empty).Trim();
        var mark = (teacherMark ?? string.Empty).Trim().ToLowerInvariant();
        var penalized = mark is "cross" or "deduct" or "wrong" or "x"
                        || teacherDeduction is < 0
                        || DeductionInText(diagnosisSummary);

        var looksLikeCanonical =
            AnswersLookEquivalent(studentAnswer, standardAnswer)
            || AnswersLookEquivalent(studentAnswer, solutionFinalFormula);

        // 看不清 / 低置信度 / 模型已标明无法识别 → 禁止保留臆测内容
        if (ShouldMarkUnrecognized(studentAnswer, studentAnswerConfidence, diagnosisSummary, looksLikeCanonical, penalized))
        {
            return new GuardResult(
                IsCorrect: false,
                StudentAnswer: UnrecognizedAnswer,
                DiagnosisSummary: MergeSummary(diagnosisSummary, "学生作答未能可靠识别，未采用臆测结果"),
                JudgeConfidence: Math.Min(judgeConfidence, 0.35m),
                ErrorType: errorType ?? 2);
        }

        if (penalized)
        {
            isCorrect = false;
            errorType ??= 2; // 计算类，默认；模型有更具体类型时保留

            if (looksLikeCanonical)
            {
                studentAnswer = UnrecognizedAnswer;
                diagnosisSummary = MergeSummary(
                    diagnosisSummary,
                    "卷面有红笔批改/扣分；学生原作答无法可靠誊写，不得按正解判对");
                judgeConfidence = Math.Min(judgeConfidence, 0.4m);
            }
            else
            {
                diagnosisSummary = MergeSummary(
                    diagnosisSummary,
                    teacherDeduction is < 0
                        ? $"卷面扣分 {teacherDeduction}"
                        : "卷面有红笔错误批改");
            }
        }
        else if (isCorrect && looksLikeCanonical && LooksSuspiciouslyPolished(studentAnswer))
        {
            // 判对且几乎是「排版完美的标准解」时按未识别处理，避免误誊正解
            studentAnswer = UnrecognizedAnswer;
            isCorrect = false;
            errorType ??= 2;
            judgeConfidence = Math.Min(judgeConfidence, 0.4m);
            diagnosisSummary = MergeSummary(diagnosisSummary, "学生作答疑似误识为正解，已标记为未识别成功");
        }

        if (string.Equals(studentAnswer, UnrecognizedAnswer, StringComparison.Ordinal))
        {
            isCorrect = false;
            errorType ??= 2;
        }

        if (!isCorrect && errorType is null)
            errorType = 2;

        if (isCorrect)
            errorType = null;

        return new GuardResult(isCorrect, studentAnswer, diagnosisSummary, judgeConfidence, errorType);
    }

    private static bool ShouldMarkUnrecognized(
        string studentAnswer,
        decimal? studentAnswerConfidence,
        string? diagnosisSummary,
        bool looksLikeCanonical,
        bool penalized)
    {
        if (IsUnrecognizedPlaceholder(studentAnswer))
            return true;

        // 模型明确表示誊写把握不足：无论填了什么都作废，防臆测
        if (studentAnswerConfidence is < LowAnswerConfidence)
            return true;

        // 诊断已说明看不清，却仍填了与正解相近的内容 → 当作臆测
        if (DiagnosisSaysUnreadable(diagnosisSummary)
            && (looksLikeCanonical || string.IsNullOrWhiteSpace(studentAnswer)))
            return true;

        _ = penalized;
        return false;
    }

    internal static bool IsUnrecognizedPlaceholder(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return false;
        var t = answer.Trim();
        if (string.Equals(t, UnrecognizedAnswer, StringComparison.Ordinal))
            return true;
        if (t.Contains(UnrecognizedAnswer, StringComparison.Ordinal))
            return true;
        // 历史占位文案
        if (t.Contains("难以辨认", StringComparison.Ordinal)
            || t.Contains("无法辨认", StringComparison.Ordinal)
            || t.Contains("被批改遮挡", StringComparison.Ordinal)
            || t.Contains("疑似正解誊写", StringComparison.Ordinal)
            || t.Contains("请对照原图", StringComparison.Ordinal)
            || t.Contains("未采用", StringComparison.Ordinal))
            return true;
        return false;
    }

    private static bool DiagnosisSaysUnreadable(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return text.Contains("看不清", StringComparison.Ordinal)
               || text.Contains("无法辨认", StringComparison.Ordinal)
               || text.Contains("难以辨认", StringComparison.Ordinal)
               || text.Contains("遮挡", StringComparison.Ordinal)
               || text.Contains("识图不确", StringComparison.Ordinal)
               || text.Contains("模糊", StringComparison.Ordinal);
    }

    private static bool DeductionInText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return DeductionRegex().IsMatch(text);
    }

    private static bool LooksSuspiciouslyPolished(string student)
    {
        if (student.Length < 24) return false;
        // 含完整「答：」+ 多个规范 LaTeX 推导的长正解，更像模型代写而非潦草手写转录
        var hasAns = student.Contains("答：", StringComparison.Ordinal)
                     || student.Contains("答:", StringComparison.Ordinal);
        var latexParts = Regex.Matches(student, @"\\frac|\\times|\\approx|\\text").Count;
        return hasAns && latexParts >= 3;
    }

    private static bool AnswersLookEquivalent(string? a, string? b)
    {
        var na = Normalize(a);
        var nb = Normalize(b);
        if (na.Length < 4 || nb.Length < 4) return false;
        if (na == nb) return true;
        if (na.Contains(nb, StringComparison.Ordinal) || nb.Contains(na, StringComparison.Ordinal))
            return Math.Min(na.Length, nb.Length) >= 8;
        return false;
    }

    private static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var t = s.Trim().ToLowerInvariant();
        t = LatexNoiseRegex().Replace(t, "");
        t = WhitespaceRegex().Replace(t, "");
        return t;
    }

    private static string MergeSummary(string? existing, string extra)
    {
        if (string.IsNullOrWhiteSpace(existing)) return extra;
        if (existing.Contains(extra, StringComparison.Ordinal)) return existing;
        return $"{existing.Trim()}；{extra}";
    }

    [GeneratedRegex(@"扣\s*\d+|减\s*\d+|-\s*\d+", RegexOptions.IgnoreCase)]
    private static partial Regex DeductionRegex();

    [GeneratedRegex(@"\$|\\|,|，|。|\s+")]
    private static partial Regex LatexNoiseRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
