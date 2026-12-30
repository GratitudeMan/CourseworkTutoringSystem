using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("AnalysisTasks")]
public class AnalysisTask
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long HomeworkId { get; set; }
    public byte Status { get; set; }
    public byte Progress { get; set; }
    public string? Stage { get; set; }
    public string? ErrorMessage { get; set; }
    /// <summary>1=Cursor 2=Personal；入队时写入，Worker 按引擎分流。</summary>
    public byte Engine { get; set; } = 1;
    public string? EngineProvider { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public Homework Homework { get; set; } = null!;
}
