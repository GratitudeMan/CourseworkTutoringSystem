using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("VectorIndexJobs")]
public class VectorIndexJob
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public string JobType { get; set; } = "daily_sync";
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int TotalCount { get; set; }
    public int SuccessCount { get; set; }
    public int FailCount { get; set; }
    public int SkippedCount { get; set; }
    public string? ErrorMessage { get; set; }
}
