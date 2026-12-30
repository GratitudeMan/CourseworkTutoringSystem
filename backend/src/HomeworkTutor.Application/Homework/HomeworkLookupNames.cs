namespace HomeworkTutor.Application.Homework;

public static class HomeworkLookupNames
{
    public static string MapQuestionType(byte questionType) => questionType switch
    {
        1 => "选择题",
        2 => "填空题",
        3 => "计算题",
        4 => "应用题",
        5 => "证明/开放题",
        _ => "其他"
    };

    public static string MapErrorType(byte errorType) => errorType switch
    {
        0 => "解法讲解",
        1 => "概念错误",
        2 => "计算错误",
        3 => "审题错误",
        4 => "方法错误",
        5 => "步骤错误",
        6 => "粗心错误",
        7 => "混淆错误",
        _ => "其他"
    };

    public static string MapReviewStatus(byte reviewStatus) => reviewStatus switch
    {
        0 => "未复习",
        1 => "已复习",
        2 => "已掌握",
        _ => "未知"
    };
}
