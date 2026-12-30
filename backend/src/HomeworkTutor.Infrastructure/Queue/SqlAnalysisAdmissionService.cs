using HomeworkTutor.Application.Common;
using HomeworkTutor.Application.Homework;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Options;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Queue;

/// <summary>无 Redis 时用 DB 按引擎统计在途/分钟准入。</summary>
public sealed class SqlAnalysisAdmissionService(
    ISqlSugarClient db,
    IOptions<AnalysisThrottleOptions> options) : IAnalysisAdmissionService
{
    public async Task AdmitAsync(AnalysisEngine engine, CancellationToken ct)
    {
        var lane = options.Value.Lane(engine);
        if (!lane.Enabled) return;

        var engineByte = (byte)engine;
        var minuteAgo = AppClock.ChinaNow.AddMinutes(-1);
        var admittedLastMinute = await db.Queryable<AnalysisTask>()
            .Where(x => x.Engine == engineByte && x.CreatedAt >= minuteAgo)
            .CountAsync(ct);
        if (admittedLastMinute >= Math.Max(1, lane.MaxAdmitPerMinute))
        {
            throw new SystemBusyException(
                "当前业务高峰，服务正忙，请稍后再提交",
                lane.RetryAfterSeconds);
        }

        var inflight = await db.Queryable<AnalysisTask>()
            .Where(x => x.Engine == engineByte && (x.Status == 0 || x.Status == 1))
            .CountAsync(ct);
        if (inflight >= Math.Max(1, lane.MaxInFlight))
        {
            throw new SystemBusyException(
                "当前业务高峰，服务正忙，请稍后再提交",
                lane.RetryAfterSeconds);
        }
    }

    public Task ReleaseInFlightAsync(AnalysisEngine engine, CancellationToken ct) => Task.CompletedTask;
}
