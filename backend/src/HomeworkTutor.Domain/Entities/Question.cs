using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("Questions")]
public class Question
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long HomeworkId { get; set; }
    public int QuestionNo { get; set; }
    public byte QuestionType { get; set; }
    public string Stem { get; set; } = string.Empty;
    public string? StudentAnswer { get; set; }
    public string? StandardAnswer { get; set; }
    public bool? IsCorrect { get; set; }

    [SugarColumn(DecimalDigits = 4)]
    public decimal? JudgeConfidence { get; set; }

    public byte JudgeMode { get; set; } = 1;
    public bool ManualConfirmed { get; set; }
    public string? ImageRegionJson { get; set; }
    public long? PublicQuestionId { get; set; }
    public byte ContributeStatus { get; set; }
    public DateTime CreatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public Homework Homework { get; set; } = null!;

    [SugarColumn(IsIgnore = true)]
    public Diagnosis? Diagnosis { get; set; }
}
