using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("TrainingVariantPrepJobs")]
public class TrainingVariantPrepJob
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long HomeworkId { get; set; }
    public long StudentId { get; set; }

    /// <summary>0 queued 1 running 2 done 3 failed</summary>
    public byte Status { get; set; }

    public byte Progress { get; set; }
    public string? Stage { get; set; }
    public int NeededCount { get; set; }
    public int ReadyCount { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
