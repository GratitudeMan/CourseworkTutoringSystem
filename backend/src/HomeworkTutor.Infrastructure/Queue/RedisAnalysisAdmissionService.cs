using HomeworkTutor.Application.Common;
using HomeworkTutor.Application.Homework;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Queue;

public sealed class RedisAnalysisAdmissionService(
    IConnectionMultiplexer redis,
    IOptions<AnalysisThrottleOptions> options,
    ILogger<RedisAnalysisAdmissionService> logger) : IAnalysisAdmissionService
{
    public async Task AdmitAsync(AnalysisEngine engine, CancellationToken ct)
    {
        var lane = options.Value.Lane(engine);
        if (!lane.Enabled) return;

        var prefix = engine.Key();
        var db = redis.GetDatabase();
        try
        {
            var minuteKey = $"analysis:{prefix}:admit:{AppClock.ChinaNow:yyyyMMddHHmm}";
            var inflightKey = $"analysis:{prefix}:inflight";

            var admit = await db.StringIncrementAsync(minuteKey);
            if (admit == 1)
                await db.KeyExpireAsync(minuteKey, TimeSpan.FromMinutes(2));

            if (admit > Math.Max(1, lane.MaxAdmitPerMinute))
            {
                await db.StringDecrementAsync(minuteKey);
                throw Busy(lane);
            }

            var inflight = await db.StringIncrementAsync(inflightKey);
            if (inflight > Math.Max(1, lane.MaxInFlight))
            {
                await db.StringDecrementAsync(inflightKey);
                await db.StringDecrementAsync(minuteKey);
                throw Busy(lane);
            }
        }
        catch (SystemBusyException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "分析限流 Redis 不可用 engine={Engine}，拒绝提交（fail-closed）", engine);
            throw new SystemBusyException(
                "当前业务高峰，服务正忙，请稍后再提交",
                lane.RetryAfterSeconds);
        }
    }

    public async Task ReleaseInFlightAsync(AnalysisEngine engine, CancellationToken ct)
    {
        var lane = options.Value.Lane(engine);
        if (!lane.Enabled) return;
        try
        {
            var db = redis.GetDatabase();
            var key = $"analysis:{engine.Key()}:inflight";
            var v = await db.StringDecrementAsync(key);
            if (v < 0)
                await db.StringSetAsync(key, 0);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "释放分析在途计数失败 engine={Engine}", engine);
        }
    }

    private static SystemBusyException Busy(EngineThrottleLane lane) =>
        new("当前业务高峰，服务正忙，请稍后再提交", lane.RetryAfterSeconds);
}
