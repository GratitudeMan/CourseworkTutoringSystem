using HomeworkTutor.Application.Homework;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HomeworkTutor.Infrastructure.Queue;

public sealed class RedisAnalysisQueuePublisher(
    IConnectionMultiplexer redis,
    IOptions<AnalysisQueueOptions> options,
    ILogger<RedisAnalysisQueuePublisher> logger) : IAnalysisQueuePublisher
{
    public async Task EnqueueAsync(long taskId, long homeworkId, AnalysisEngine engine, CancellationToken ct)
    {
        var lane = options.Value.Lane(engine);
        var db = redis.GetDatabase();
        try
        {
            await db.StreamAddAsync(
                lane.StreamKey,
                [
                    new NameValueEntry("taskId", taskId.ToString()),
                    new NameValueEntry("homeworkId", homeworkId.ToString()),
                    new NameValueEntry("engine", engine.Key()),
                ]);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "写入分析队列失败 engine={Engine} taskId={TaskId}", engine, taskId);
            throw;
        }
    }
}
