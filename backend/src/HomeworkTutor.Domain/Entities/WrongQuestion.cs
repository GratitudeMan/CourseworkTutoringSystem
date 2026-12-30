using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("WrongQuestions")]
public class WrongQuestion
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long StudentId { get; set; }
    public long QuestionId { get; set; }
    public long HomeworkId { get; set; }
    public byte ReviewStatus { get; set; }
    public DateTime? NextReviewAt { get; set; }
    public DateTime CreatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public Question Question { get; set; } = null!;
}
