using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("TrainingPlanItems")]
public class TrainingPlanItem
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long TrainingPlanId { get; set; }
    public long QuestionBankId { get; set; }
    public int SortOrder { get; set; }
    public bool? IsCorrect { get; set; }
    public DateTime? AnsweredAt { get; set; }

    /// <summary>选择题选项键 / 填空文本；应用题可空。</summary>
    public string? StudentAnswer { get; set; }

    /// <summary>应用题解题过程图 ossKey JSON 数组。</summary>
    public string? AnswerImageKeysJson { get; set; }
}
