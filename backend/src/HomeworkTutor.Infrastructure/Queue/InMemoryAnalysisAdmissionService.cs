using HomeworkTutor.Application.Common;
using HomeworkTutor.Application.Homework;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Queue;

/// <summary>无 Redis 时的进程内限流（单机开发）。</summary>
public sealed class InMemoryAnalysisAdmissionService(IOptions<AnalysisThrottleOptions> options)
    : IAnalysisAdmissionService
{
    private static readonly ConcurrentDictionary<string, int> InFlight = new();
    private static readonly ConcurrentDictionary<string, int> MinuteCounts = new();
    private static readonly object Gate = new();

    public Task AdmitAsync(AnalysisEngine engine, CancellationToken ct)
    {
        var lane = options.Value.Lane(engine);
        if (!lane.Enabled) return Task.CompletedTask;

        var prefix = engine.Key();
        lock (Gate)
        {
            var minuteKey = $"{prefix}:{AppClock.ChinaNow:yyyyMMddHHmm}";
            var admit = MinuteCounts.AddOrUpdate(minuteKey, 1, (_, v) => v + 1);
            foreach (var k in MinuteCounts.Keys)
            {
                if (!k.StartsWith(prefix + ":", StringComparison.Ordinal)) continue;
                if (k != minuteKey) MinuteCounts.TryRemove(k, out _);
            }

            if (admit > Math.Max(1, lane.MaxAdmitPerMinute))
            {
                MinuteCounts.AddOrUpdate(minuteKey, 0, (_, v) => Math.Max(0, v - 1));
                throw new SystemBusyException(
                    "当前业务高峰，服务正忙，请稍后再提交",
                    lane.RetryAfterSeconds);
            }

            var next = InFlight.AddOrUpdate(prefix, 1, (_, v) => v + 1);
            if (next > Math.Max(1, lane.MaxInFlight))
            {
                InFlight.AddOrUpdate(prefix, 0, (_, v) => Math.Max(0, v - 1));
                MinuteCounts.AddOrUpdate(minuteKey, 0, (_, v) => Math.Max(0, v - 1));
                throw new SystemBusyException(
                    "当前业务高峰，服务正忙，请稍后再提交",
                    lane.RetryAfterSeconds);
            }
        }

        return Task.CompletedTask;
    }

    public Task ReleaseInFlightAsync(AnalysisEngine engine, CancellationToken ct)
    {
        var lane = options.Value.Lane(engine);
        if (!lane.Enabled) return Task.CompletedTask;
        var prefix = engine.Key();
        InFlight.AddOrUpdate(prefix, 0, (_, v) => Math.Max(0, v - 1));
        return Task.CompletedTask;
    }
}
