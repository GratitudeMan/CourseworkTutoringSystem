using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("Homeworks")]
public class Homework
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long StudentId { get; set; }
    public byte SourceType { get; set; }
    public string Subject { get; set; } = "数学";
    public string? Title { get; set; }
    public byte Status { get; set; }
    public int TotalQuestions { get; set; }
    public int CorrectCount { get; set; }
    public int WrongCount { get; set; }
    public DateTime SubmittedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public Student Student { get; set; } = null!;

    [SugarColumn(IsIgnore = true)]
    public ICollection<HomeworkImage> Images { get; set; } = [];

    [SugarColumn(IsIgnore = true)]
    public ICollection<Question> Questions { get; set; } = [];

    [SugarColumn(IsIgnore = true)]
    public AnalysisTask? AnalysisTask { get; set; }
}
