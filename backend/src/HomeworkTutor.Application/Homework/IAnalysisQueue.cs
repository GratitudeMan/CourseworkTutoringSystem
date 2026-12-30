namespace HomeworkTutor.Application.Homework;

public interface IAnalysisQueuePublisher
{
    Task EnqueueAsync(long taskId, long homeworkId, AnalysisEngine engine, CancellationToken ct);
}

public interface IAnalysisQueueConsumer
{
    /// <summary>阻塞式拉取一条指定引擎的待处理任务；无消息时返回 null。</summary>
    Task<AnalysisQueueMessage?> DequeueAsync(AnalysisEngine engine, CancellationToken ct);

    Task AckAsync(AnalysisQueueMessage message, CancellationToken ct);
}

public sealed record AnalysisQueueMessage(
    long TaskId,
    long HomeworkId,
    AnalysisEngine Engine,
    string? StreamId = null);
