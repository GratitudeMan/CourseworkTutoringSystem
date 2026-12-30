namespace HomeworkTutor.Application.Homework;

/// <summary>
/// 解题内容的前端渲染格式。
/// </summary>
public static class SolutionContentFormats
{
    public const string Latex = "latex";
    public const string Markdown = "markdown";
    public const string Plain = "plain";
}

public static class Subjects
{
    public const string Math = "数学";
    public const string Chinese = "语文";
    public const string English = "英语";
    public const string Physics = "物理";
    public const string Chemistry = "化学";

    public static readonly string[] All =
    [
        Math, Chinese, English, Physics, Chemistry
    ];

    public static string Normalize(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
            return Math;

        return subject.Trim() switch
        {
            "math" or "Math" or "MATH" => Math,
            "chinese" or "Chinese" => Chinese,
            "english" or "English" => English,
            "physics" or "Physics" or "PHY" => Physics,
            "chemistry" or "Chemistry" or "CHEM" => Chemistry,
            "string" or "null" => Math,
            _ => subject.Trim()
        };
    }

    public static string GetContentFormat(string subject) => Normalize(subject) switch
    {
        Math or Physics or Chemistry => SolutionContentFormats.Latex,
        Chinese => SolutionContentFormats.Markdown,
        English => SolutionContentFormats.Plain,
        _ => SolutionContentFormats.Plain
    };
}
