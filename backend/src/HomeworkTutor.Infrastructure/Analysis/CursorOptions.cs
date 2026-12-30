namespace HomeworkTutor.Infrastructure.Analysis;

public class CursorOptions
{
    public const string SectionName = "Cursor";

    public bool Enabled { get; set; } = true;
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.cursor.com";
    public string ModelId { get; set; } = "default";
    public int PollIntervalSeconds { get; set; } = 5;
    public int TimeoutSeconds { get; set; } = 180;
    /// <summary>问 AI 老师单轮等待上限（秒），默认 90。</summary>
    public int TutorTimeoutSeconds { get; set; } = 90;

    /// <summary>同一作业多页并行分析上限（每页仍单独请求，保证切题框准确）。</summary>
    public int MaxParallelPages { get; set; } = 3;
}
