using System.Text.RegularExpressions;
using HomeworkTutor.Application.Training;

namespace HomeworkTutor.Infrastructure.Training;

/// <summary>
/// 变式出题技能画像：区分「单纯换数计算」与「规律/拓展/代数」等，避免练类似题降难度。
/// </summary>
internal static partial class VariantSkillClassifier
{
    public const string BasicCalc = "basic_calc";
    public const string PatternExtension = "pattern_extension";
    public const string Algebraic = "algebraic";
    public const string Geometry = "geometry";
    public const string WordProblem = "word_problem";
    public const string General = "general";

    public static string Classify(WrongSeedDto seed)
    {
        var stem = seed.Stem ?? "";
        var ans = $"{seed.StandardAnswer}\n{seed.StudentAnswer}";
        var diag = seed.DiagnosisSummary ?? "";
        var blob = $"{stem}\n{ans}\n{diag}";

        if (LooksLikeGeometry(blob))
            return Geometry;
        if (seed.QuestionType == 4 || LooksLikeWordProblem(stem))
            return WordProblem;
        if (LooksLikePatternExtension(stem, ans, diag))
            return PatternExtension;
        if (LooksLikeAlgebraic(blob))
            return Algebraic;
        if (seed.QuestionType is 2 or 3 && LooksLikePlainArithmetic(stem))
            return BasicCalc;
        return General;
    }

    /// <summary>仅基础四则换数可用本地变式；拓展/规律/代数必须走 LLM。</summary>
    public static bool AllowLocalNumberMorph(WrongSeedDto seed)
        => Classify(seed) == BasicCalc;

    public static string DescribeForPrompt(string profile) => profile switch
    {
        PatternExtension =>
            "规律/拓展题：考察位值、重复数字、10^n 转化、完全平方式等思维方法，难度与原题同级；禁止改成两位数×两位数的普通竖式计算。",
        Algebraic =>
            "代数转化题：保留设元、公式变形、因式/完全平方等思路，更换参数与位数即可；禁止降为一步口算。",
        Geometry =>
            "几何题：保留图形关系与推理步骤难度，可改角度/边长数字；不要改成纯计算填空。",
        WordProblem =>
            "应用题：保留数量关系与解题步骤复杂度，更换情境数字；不要改成纯算式。",
        BasicCalc =>
            "基础计算题：可更换数字生成同类四则运算巩固题。",
        _ =>
            "与原题同考点、同难度；禁止明显降低思维要求。"
    };

    private static bool LooksLikePatternExtension(string stem, string answers, string diagnosis)
    {
        if (PatternCueRegex().IsMatch(stem) || PatternCueRegex().IsMatch(diagnosis))
            return true;
        if (PowerOfTenRegex().IsMatch(answers) || PowerOfTenRegex().IsMatch(stem))
            return true;
        if (RepeatingDigitRunRegex().IsMatch(stem))
            return true;
        // 超长相同因数相乘：333…×333… / n个3
        if (LongNumberRegex().IsMatch(stem) && (stem.Contains('×') || stem.Contains('*') || stem.Contains('ｘ')))
            return true;
        if (DigitCountCueRegex().IsMatch(stem))
            return true;
        return false;
    }

    private static bool LooksLikeAlgebraic(string blob) =>
        AlgebraCueRegex().IsMatch(blob);

    private static bool LooksLikeGeometry(string blob) =>
        GeometryCueRegex().IsMatch(blob);

    private static bool LooksLikeWordProblem(string stem) =>
        stem.Length > 40
        && (stem.Contains('？') || stem.Contains('?') || stem.Contains("多少", StringComparison.Ordinal))
        && !LooksLikePlainArithmetic(stem);

    private static bool LooksLikePlainArithmetic(string stem)
    {
        if (LooksLikePatternExtension(stem, "", ""))
            return false;
        if (stem.Length > 80)
            return false;
        // 短题干 + 简单四则，且数字都不太长
        if (!ArithmeticExprRegex().IsMatch(stem))
            return false;
        foreach (Match m in LongNumberRegex().Matches(stem))
        {
            if (m.Value.Length >= 6)
                return false;
        }

        return true;
    }

    [GeneratedRegex(@"规律|拓展|位值|重复数字|相同数字|完全平方|代数转化|设\s*[a-zA-Z]=|10\s*\^\s*\{?\d", RegexOptions.IgnoreCase)]
    private static partial Regex PatternCueRegex();

    [GeneratedRegex(@"10\s*\^\s*\{?\d|10\s*ⁿ|/?\s*9\b|／\s*9", RegexOptions.IgnoreCase)]
    private static partial Regex PowerOfTenRegex();

    [GeneratedRegex(@"(\d)\1{5,}")]
    private static partial Regex RepeatingDigitRunRegex();

    [GeneratedRegex(@"\d{6,}")]
    private static partial Regex LongNumberRegex();

    [GeneratedRegex(@"\d+\s*个\s*[0-9]|相乘|连乘")]
    private static partial Regex DigitCountCueRegex();

    [GeneratedRegex(@"设\s*[a-zA-Z]|方程|未知数|因式|配方|完全平方|代数", RegexOptions.IgnoreCase)]
    private static partial Regex AlgebraCueRegex();

    [GeneratedRegex(@"如图|图中|△|∠|三角形|扇形|圆|阴影|面积|周长")]
    private static partial Regex GeometryCueRegex();

    [GeneratedRegex(@"\d+(?:\.\d+)?\s*[+\-×÷*/]\s*\d+(?:\.\d+)?")]
    private static partial Regex ArithmeticExprRegex();
}
