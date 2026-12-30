using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("ChatSessions")]
public class ChatSession
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long? QuestionId { get; set; }
    public long? TrainingPlanItemId { get; set; }
    public long StudentId { get; set; }
    public int RoundCount { get; set; }
    public int MaxRounds { get; set; } = 10;
    public byte Status { get; set; } = 1; // 1 active 2 closed
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
