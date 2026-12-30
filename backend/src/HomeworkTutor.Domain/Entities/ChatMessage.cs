using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("ChatMessages")]
public class ChatMessage
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long SessionId { get; set; }
    /// <summary>1 user 2 assistant 3 system</summary>
    public byte Role { get; set; }
    public string Content { get; set; } = string.Empty;
    public int? TokenUsed { get; set; }
    public DateTime CreatedAt { get; set; }
}
