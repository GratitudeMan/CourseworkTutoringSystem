using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("Diagnoses")]
public class Diagnosis
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long QuestionId { get; set; }
    public byte ErrorType { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string? DetailJson { get; set; }

    [SugarColumn(DecimalDigits = 4)]
    public decimal? Confidence { get; set; }

    public DateTime CreatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public Question Question { get; set; } = null!;
}
