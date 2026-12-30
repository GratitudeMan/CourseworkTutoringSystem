using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("TrainingPlans")]
public class TrainingPlan
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long StudentId { get; set; }
    public long? HomeworkId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? TargetKnowledgePointsJson { get; set; }
    public int QuestionCount { get; set; }
    public int CompletedCount { get; set; }
    public byte Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
