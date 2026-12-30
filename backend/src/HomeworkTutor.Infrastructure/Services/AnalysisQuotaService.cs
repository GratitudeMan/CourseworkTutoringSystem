using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Llm;
using HomeworkTutor.Domain.Entities;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Services;

public sealed class AnalysisQuotaService(
    ISqlSugarClient db,
    IUserLlmSettingsService llmSettings) : IAnalysisQuotaService
{
    private const int FallbackLimit = 3;

    public async Task<AnalysisQuotaDto> GetAsync(long studentId, CancellationToken ct)
    {
        var day = TodayChinaDate();
        var personal = await HasEnabledPersonalLlmAsync(studentId, ct);
        if (personal)
        {
            return new AnalysisQuotaDto(
                Limit: 0,
                Used: 0,
                Remaining: int.MaxValue,
                UsageDate: day.ToString("yyyy-MM-dd"),
                Unlimited: true,
                PersonalLlmEnabled: true);
        }

        var limit = await ResolveLimitAsync(studentId, ct);
        await ReconcileFloorFromExistingHomeworksAsync(studentId, day, ct);
        var used = await GetTrackedUsedAsync(studentId, day, ct);
        return new AnalysisQuotaDto(
            limit,
            used,
            Math.Max(0, limit - used),
            day.ToString("yyyy-MM-dd"),
            Unlimited: false,
            PersonalLlmEnabled: false);
    }

    public async Task EnsureCanUploadAsync(long studentId, int additionalFiles, CancellationToken ct)
    {
        if (additionalFiles < 0) return;
        var quota = await GetAsync(studentId, ct);
        if (quota.Unlimited || quota.Remaining > 0) return;

        throw new InvalidOperationException(
            $"今日分析次数已用完（上限 {quota.Limit} 次/天，平台）。" +
            "配置个人大模型后可不限次；失败不占用次数，删除作业不返还");
    }

    public async Task ReserveAsync(long studentId, CancellationToken ct)
    {
        if (studentId <= 0) return;
        if (await HasEnabledPersonalLlmAsync(studentId, ct))
            return; // 个人模型：不占平台额度

        var day = TodayChinaDate();
        var limit = await ResolveLimitAsync(studentId, ct);
        await ReconcileFloorFromExistingHomeworksAsync(studentId, day, ct);

        var tran = await db.Ado.UseTranAsync(async () =>
        {
            var rows = await db.Queryable<StudentDailyAnalysisUsage>()
                .Where(x => x.StudentId == studentId && x.UsageDate == day)
                .With(SqlWith.UpdLock)
                .Take(1)
                .ToListAsync(ct);

            var now = AppClock.ChinaNow;
            if (rows.Count == 0)
            {
                if (limit < 1)
                    throw new InvalidOperationException("今日分析次数已用完");

                await db.Insertable(new StudentDailyAnalysisUsage
                {
                    StudentId = studentId,
                    UsageDate = day,
                    UploadCount = 1,
                    UpdatedAt = now
                }).ExecuteCommandAsync(ct);
                return;
            }

            var row = rows[0];
            if (row.UploadCount >= limit)
            {
                throw new InvalidOperationException(
                    $"今日分析次数已用完（上限 {limit} 次/天，平台）。" +
                    "配置个人大模型后可不限次；失败不占用次数，删除作业不返还");
            }

            row.UploadCount += 1;
            row.UpdatedAt = now;
            await db.Updateable(row)
                .UpdateColumns(x => new { x.UploadCount, x.UpdatedAt })
                .ExecuteCommandAsync(ct);
        });

        if (!tran.IsSuccess)
            throw tran.ErrorException
                  ?? new InvalidOperationException(tran.ErrorMessage ?? "占用分析次数失败");
    }

    public async Task ReleaseAsync(long studentId, CancellationToken ct)
    {
        if (studentId <= 0) return;
        // 个人模型路径未占用额度；若当日无记录则直接返回
        if (await HasEnabledPersonalLlmAsync(studentId, ct))
            return;

        var day = TodayChinaDate();
        var now = AppClock.ChinaNow;
        var rows = await db.Queryable<StudentDailyAnalysisUsage>()
            .Where(x => x.StudentId == studentId && x.UsageDate == day)
            .Take(1)
            .ToListAsync(ct);
        if (rows.Count == 0) return;

        var row = rows[0];
        if (row.UploadCount <= 0) return;
        row.UploadCount -= 1;
        row.UpdatedAt = now;
        await db.Updateable(row)
            .UpdateColumns(x => new { x.UploadCount, x.UpdatedAt })
            .ExecuteCommandAsync(ct);
    }

    public Task RecordUploadsAsync(long studentId, int fileCount, CancellationToken ct)
        => Task.CompletedTask;

    public async Task<AnalysisEngine> ResolveEngineAsync(long studentId, CancellationToken ct)
    {
        return await HasEnabledPersonalLlmAsync(studentId, ct)
            ? AnalysisEngine.Personal
            : AnalysisEngine.Cursor;
    }

    private async Task<bool> HasEnabledPersonalLlmAsync(long studentId, CancellationToken ct)
    {
        var userId = await ResolveUserIdAsync(studentId, ct);
        if (userId <= 0) return false;
        var creds = await llmSettings.ResolveEnabledAsync(userId, ct);
        return creds is not null;
    }

    private async Task<long> ResolveUserIdAsync(long studentId, CancellationToken ct)
    {
        var rows = await db.Queryable<Student>()
            .Where(s => s.Id == studentId)
            .Select(s => s.UserId)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count == 0 ? 0 : rows[0];
    }

    private async Task<int> ResolveLimitAsync(long studentId, CancellationToken ct)
    {
        var limits = await db.Queryable<Student>()
            .Where(s => s.Id == studentId)
            .Select(s => s.DailyAnalysisLimit)
            .Take(1)
            .ToListAsync(ct);
        if (limits.Count == 0) return FallbackLimit;
        return limits[0] > 0 ? limits[0] : FallbackLimit;
    }

    private async Task<int> GetTrackedUsedAsync(long studentId, DateTime day, CancellationToken ct)
    {
        var rows = await db.Queryable<StudentDailyAnalysisUsage>()
            .Where(x => x.StudentId == studentId && x.UsageDate == day)
            .Select(x => x.UploadCount)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count == 0 ? 0 : Math.Max(0, rows[0]);
    }

    private async Task ReconcileFloorFromExistingHomeworksAsync(
        long studentId, DateTime dayChina, CancellationToken ct)
    {
        // SubmittedAt 存北京时间，按自然日 [day, day+1) 统计
        var start = dayChina.Date;
        var end = start.AddDays(1);
        var live = await db.Queryable<Homework>()
            .Where(h => h.StudentId == studentId
                        && h.SubmittedAt >= start
                        && h.SubmittedAt < end
                        && (h.Status == 1 || h.Status == 2))
            .CountAsync(ct);
        if (live <= 0) return;

        var now = AppClock.ChinaNow;
        var rows = await db.Queryable<StudentDailyAnalysisUsage>()
            .Where(x => x.StudentId == studentId && x.UsageDate == dayChina)
            .Take(1)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            await db.Insertable(new StudentDailyAnalysisUsage
            {
                StudentId = studentId,
                UsageDate = dayChina,
                UploadCount = live,
                UpdatedAt = now
            }).ExecuteCommandAsync(ct);
            return;
        }

        var row = rows[0];
        if (row.UploadCount >= live) return;
        row.UploadCount = live;
        row.UpdatedAt = now;
        await db.Updateable(row)
            .UpdateColumns(x => new { x.UploadCount, x.UpdatedAt })
            .ExecuteCommandAsync(ct);
    }

    internal static DateTime TodayChinaDate() => AppClock.ChinaNow.Date;
}
