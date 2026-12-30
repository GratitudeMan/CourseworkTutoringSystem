using HomeworkTutor.Application.Homework;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Queue;

/// <summary>启动时把遗留 Status=0 任务按引擎补进对应 Redis Stream。</summary>
public sealed class AnalysisQueueRequeueHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<AnalysisQueueOptions> queueOptions,
    IOptions<RedisOptions> redisOptions,
    ILogger<AnalysisQueueRequeueHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(redisOptions.Value.ConnectionString)) return;
        if (!queueOptions.Value.RequeuePendingFromDb) return;

        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
            var publisher = scope.ServiceProvider.GetRequiredService<IAnalysisQueuePublisher>();
            var pending = await db.Queryable<AnalysisTask>()
                .Where(x => x.Status == 0)
                .OrderBy(x => x.CreatedAt)
                .Take(200)
                .ToListAsync(cancellationToken);

            var cursor = 0;
            var personal = 0;
            foreach (var t in pending)
            {
                var engine = AnalysisEngineExtensions.Parse(t.Engine);
                await publisher.EnqueueAsync(t.Id, t.HomeworkId, engine, cancellationToken);
                if (engine == AnalysisEngine.Personal) personal++;
                else cursor++;
            }

            if (pending.Count > 0)
            {
                logger.LogInformation(
                    "已补偿入队遗留分析任务 {Total} 条（cursor={Cursor}, personal={Personal}）",
                    pending.Count, cursor, personal);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "补偿入队遗留分析任务失败");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
