using HomeworkTutor.Application.Homework;
using HomeworkTutor.Domain.Entities;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Queue;

public sealed class NoOpAnalysisQueuePublisher : IAnalysisQueuePublisher
{
    public Task EnqueueAsync(long taskId, long homeworkId, AnalysisEngine engine, CancellationToken ct) =>
        Task.CompletedTask;
}

/// <summary>从 DB 认领指定引擎 Status=0 的任务（无 Redis 时）。</summary>
public sealed class DbAnalysisQueueConsumer(ISqlSugarClient db) : IAnalysisQueueConsumer
{
    public async Task<AnalysisQueueMessage?> DequeueAsync(AnalysisEngine engine, CancellationToken ct)
    {
        var engineByte = (byte)engine;
        var tasks = await db.Queryable<AnalysisTask>()
            .Where(x => x.Status == 0 && x.Engine == engineByte)
            .OrderBy(x => x.CreatedAt)
            .Take(1)
            .ToListAsync(ct);
        if (tasks.Count == 0)
        {
            await Task.Delay(1500, ct);
            return null;
        }

        var t = tasks[0];
        return new AnalysisQueueMessage(t.Id, t.HomeworkId, engine);
    }

    public Task AckAsync(AnalysisQueueMessage message, CancellationToken ct) => Task.CompletedTask;
}
