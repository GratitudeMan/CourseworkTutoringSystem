using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using HomeworkTutor.Application.Training;
using Microsoft.Extensions.Logging;

namespace HomeworkTutor.Infrastructure.Training;

/// <summary>
/// 填空/计算题本地换数变式：识别四则运算并重算答案；失败返回 null。
/// </summary>
public sealed partial class LocalNumberMorphVariantGenerator(ILogger<LocalNumberMorphVariantGenerator> logger)
{
    public GeneratedVariantDto? TryMorph(WrongSeedDto seed)
    {
        if (seed.QuestionType is not (2 or 3))
            return null;

        // 规律/拓展/代数等不得本地换数，否则会降成普通计算题
        if (!VariantSkillClassifier.AllowLocalNumberMorph(seed))
        {
            logger.LogInformation(
                "跳过本地变式（需保持原题难度/题型）qId={QuestionId} profile={Profile}",
                seed.QuestionId, VariantSkillClassifier.Classify(seed));
            return null;
        }

        var stem = seed.Stem?.Trim() ?? "";
        var answer = seed.StandardAnswer?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(stem) || string.IsNullOrWhiteSpace(answer))
            return null;
        if (stem.Contains("A.", StringComparison.Ordinal) || stem.Length > 100)
            return null;

        var matches = NumberRegex().Matches(stem);
        if (matches.Count < 2)
            return null;

        try
        {
            var oldVals = matches.Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
            var newVals = oldVals.Select(MorphNumber).ToList();
            // 至少改掉两个数
            if (oldVals.Zip(newVals, (a, b) => a == b).Count(x => !x) < 2)
            {
                for (var i = 0; i < newVals.Count && i < 2; i++)
                    newVals[i] = MorphNumber(oldVals[i] + 3);
            }

            var newStem = ReplaceNumbersInOrder(stem, newVals);
            var expr = ExtractArithmeticExpr(newStem);
            if (expr is null)
                return null;

            var computed = Evaluate(expr);
            if (computed is null)
                return null;

            var newAnswer = FormatAnswer(computed.Value, answer);
            if (SharesTooMany(stem, newStem))
                return null;

            logger.LogInformation(
                "本地变式成功 qId={QuestionId} expr={Expr} ans={Ans}",
                seed.QuestionId, expr, newAnswer);

            return new GeneratedVariantDto(
                seed.SourceIndex,
                seed.QuestionType,
                seed.ErrorType,
                newStem,
                null,
                newAnswer,
                $"针对「{seed.ErrorTypeName}」的同类计算变式，数字已更换。");
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "本地变式失败 qId={QuestionId}", seed.QuestionId);
            return null;
        }
    }

    private static decimal MorphNumber(decimal v)
    {
        var rng = Random.Shared;
        if (v == 0) return rng.Next(2, 9);
        if (Math.Abs(v) < 1)
            return Math.Round((decimal)(rng.NextDouble() * 0.8 + 0.2), 2);

        var iv = (int)Math.Round(Math.Abs(v));
        if (iv is >= 1 and <= 20)
        {
            int n;
            do { n = rng.Next(2, 21); } while (n == iv);
            return n;
        }

        var delta = Math.Max(2, iv / 5);
        int candidate;
        do { candidate = iv + rng.Next(-delta, delta + 1); } while (candidate == iv || candidate <= 0);
        return candidate;
    }

    private static string? ExtractArithmeticExpr(string stem)
    {
        var normalized = stem.Replace('×', '*').Replace('÷', '/').Replace('（', '(').Replace('）', ')');
        var m = ExprRegex().Match(normalized);
        if (!m.Success) return null;
        return m.Value.Trim().TrimEnd('=', '（', '(').Trim().Replace('×', '*').Replace('÷', '/');
    }

    private static decimal? Evaluate(string expr)
    {
        try
        {
            var obj = new DataTable().Compute(expr, string.Empty);
            if (obj is DBNull) return null;
            return Convert.ToDecimal(obj, CultureInfo.InvariantCulture);
        }
        catch
        {
            return null;
        }
    }

    private static string FormatAnswer(decimal value, string oldAnswer)
    {
        if (oldAnswer.Contains('.') || value != Math.Truncate(value))
            return Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);
        return ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
    }

    private static string ReplaceNumbersInOrder(string text, IReadOnlyList<decimal> newVals)
    {
        var i = 0;
        return NumberRegex().Replace(text, _ =>
        {
            if (i >= newVals.Count) return _.Value;
            var v = newVals[i++];
            return FormatAnswer(v, "0");
        });
    }

    private static bool SharesTooMany(string a, string b)
    {
        var na = NumberRegex().Matches(a).Select(m => m.Value).Where(v => v is not "1" and not "2").ToHashSet();
        var nb = NumberRegex().Matches(b).Select(m => m.Value).Where(v => v is not "1" and not "2").ToHashSet();
        if (na.Count == 0) return false;
        var o = na.Intersect(nb).Count();
        return o >= 2 && o * 2 >= na.Count;
    }

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\d+(?:\.\d+)?\s*[+\-*/×÷]\s*\d+(?:\.\d+)?(?:\s*[+\-*/×÷]\s*\d+(?:\.\d+)?)*")]
    private static partial Regex ExprRegex();
}
