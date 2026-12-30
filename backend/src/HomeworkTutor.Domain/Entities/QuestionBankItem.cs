using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("QuestionBank")]
public class QuestionBankItem
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public string Subject { get; set; } = "数学";
    public byte Grade { get; set; }
    public byte QuestionType { get; set; }
    public string Stem { get; set; } = string.Empty;
    public string? OptionsJson { get; set; }
    public string? StandardAnswer { get; set; }
    public string? AnswerKeyPoints { get; set; }
    public byte Difficulty { get; set; } = 3;
    public byte SourceType { get; set; } = 1;
    public long? SourceQuestionId { get; set; }
    /// <summary>变式指纹（题干结构+题型+错因），用于缓存复用。</summary>
    public string? VariantKey { get; set; }
    public byte ReviewStatus { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
