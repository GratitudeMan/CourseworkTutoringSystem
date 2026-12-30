using System.Threading.Channels;
using HomeworkTutor.Application.Homework;

namespace HomeworkTutor.Infrastructure.Queue;

/// <summary>无 Redis 时：按引擎分 Channel（单机）。</summary>
public sealed class InMemoryAnalysisQueue : IAnalysisQueuePublisher, IAnalysisQueueConsumer
{
    private static readonly Channel<AnalysisQueueMessage> CursorChannel = Create();
    private static readonly Channel<AnalysisQueueMessage> PersonalChannel = Create();

    private static Channel<AnalysisQueueMessage> Create() =>
        Channel.CreateUnbounded<AnalysisQueueMessage>(
            new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

    private static Channel<AnalysisQueueMessage> For(AnalysisEngine engine) =>
        engine == AnalysisEngine.Personal ? PersonalChannel : CursorChannel;

    public Task EnqueueAsync(long taskId, long homeworkId, AnalysisEngine engine, CancellationToken ct)
    {
        For(engine).Writer.TryWrite(new AnalysisQueueMessage(taskId, homeworkId, engine));
        return Task.CompletedTask;
    }

    public async Task<AnalysisQueueMessage?> DequeueAsync(AnalysisEngine engine, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            return await For(engine).Reader.ReadAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    public Task AckAsync(AnalysisQueueMessage message, CancellationToken ct) => Task.CompletedTask;
}
