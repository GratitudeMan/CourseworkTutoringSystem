using HomeworkTutor.Application.Homework;

namespace HomeworkTutor.Infrastructure.Queue;

public class RedisOptions
{
    public const string SectionName = "Redis";

    /// <summary>为空则限流/队列走 SQL/DB 实现。</summary>
    public string ConnectionString { get; set; } = "";
}

public class EngineThrottleLane
{
    public bool Enabled { get; set; } = true;
    public int MaxInFlight { get; set; } = 5;
    public int MaxAdmitPerMinute { get; set; } = 1;
    public int RetryAfterSeconds { get; set; } = 60;
}

public class AnalysisThrottleOptions
{
    public const string SectionName = "AnalysisThrottle";

    public EngineThrottleLane Cursor { get; set; } = new()
    {
        Enabled = true,
        MaxInFlight = 5,
        MaxAdmitPerMinute = 1,
        RetryAfterSeconds = 60,
    };

    public EngineThrottleLane Personal { get; set; } = new()
    {
        Enabled = true,
        MaxInFlight = 8,
        MaxAdmitPerMinute = 3,
        RetryAfterSeconds = 20,
    };

    public EngineThrottleLane Lane(AnalysisEngine engine) =>
        engine == AnalysisEngine.Personal ? Personal : Cursor;
}

public class EngineQueueLane
{
    public string StreamKey { get; set; } = "homework:analyze";
    public string ConsumerGroup { get; set; } = "analysis-workers";
    public string ConsumerName { get; set; } = "";
    public int Concurrency { get; set; } = 3;
}

public class AnalysisQueueOptions
{
    public const string SectionName = "AnalysisQueue";

    public EngineQueueLane Cursor { get; set; } = new()
    {
        StreamKey = "homework:analyze:cursor",
        ConsumerGroup = "analysis-workers-cursor",
        Concurrency = 2,
    };

    public EngineQueueLane Personal { get; set; } = new()
    {
        StreamKey = "homework:analyze:personal",
        ConsumerGroup = "analysis-workers-personal",
        Concurrency = 4,
    };

    public int DequeueBlockMs { get; set; } = 2000;
    public bool RequeuePendingFromDb { get; set; } = true;

    public EngineQueueLane Lane(AnalysisEngine engine) =>
        engine == AnalysisEngine.Personal ? Personal : Cursor;
}
