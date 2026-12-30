using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Reports;
using HomeworkTutor.Domain.Entities;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Services;

public class ReportService(ISqlSugarClient db) : IReportService
{
    private const int RangeDays = 14;

    public async Task<DashboardResponse?> GetDashboardAsync(
        long studentId,
        string? subject,
        CancellationToken ct)
    {
        var students = await db.Queryable<Student>()
            .Where(x => x.Id == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (students.Count == 0) return null;

        var student = students[0];
        var filterSubject = NormalizeSubjectFilter(subject);
        var nowCn = AppClock.ChinaNow;
        var weekEndCn = nowCn.Date;
        var weekStartCn = weekEndCn.AddDays(-(RangeDays - 1));
        var weekLabel = $"{weekStartCn.Month}/{weekStartCn.Day} - {weekEndCn.Month}/{weekEndCn.Day}";

        var homeworkCount = await db.Queryable<Homework>()
            .Where(x => x.StudentId == studentId && x.SubmittedAt >= weekStartCn)
            .WhereIF(filterSubject is not null, x => x.Subject == filterSubject)
            .CountAsync(ct);

        var doneHomeworks = await db.Queryable<Homework>()
            .Where(x => x.StudentId == studentId && x.SubmittedAt >= weekStartCn && x.Status == 2)
            .WhereIF(filterSubject is not null, x => x.Subject == filterSubject)
            .Select(x => new
            {
                x.Id,
                x.TotalQuestions,
                x.CorrectCount,
                x.WrongCount,
                At = x.CompletedAt ?? x.SubmittedAt
            })
            .ToListAsync(ct);

        var totalQuestions = doneHomeworks.Sum(x => x.TotalQuestions);
        var correctCount = doneHomeworks.Sum(x => x.CorrectCount);
        var accuracyPercent = totalQuestions <= 0
            ? 0
            : (int)Math.Round(correctCount * 100.0 / totalQuestions);

        var wrongQuery = db.Queryable<WrongQuestion, Homework>(
                (w, h) => new JoinQueryInfos(JoinType.Inner, w.HomeworkId == h.Id))
            .Where((w, h) => w.StudentId == studentId && w.CreatedAt >= weekStartCn);
        if (filterSubject is not null)
            wrongQuery = wrongQuery.Where((w, h) => h.Subject == filterSubject);
        var wrongCount = await wrongQuery.CountAsync(ct);

        var trainingCompleted = await CountTrainingAsync(
            studentId, weekStartCn, filterSubject, completedOnly: true, ct);
        var trainingStarted = await CountTrainingAsync(
            studentId, weekStartCn, filterSubject, completedOnly: false, ct);
        var trainingRate = trainingStarted == 0
            ? 0m
            : Math.Round((decimal)trainingCompleted / trainingStarted, 2);

        var errorGroups = await db.Queryable<WrongQuestion, Diagnosis, Homework>(
                (w, d, h) => new JoinQueryInfos(
                    JoinType.Left, w.QuestionId == d.QuestionId,
                    JoinType.Inner, w.HomeworkId == h.Id))
            .Where((w, d, h) => w.StudentId == studentId && w.CreatedAt >= weekStartCn)
            .WhereIF(filterSubject is not null, (w, d, h) => h.Subject == filterSubject)
            .GroupBy((w, d, h) => d.ErrorType)
            .Select((w, d, h) => new
            {
                ErrorType = d.ErrorType,
                Cnt = SqlFunc.AggregateCount(w.Id)
            })
            .ToListAsync(ct);

        var errorTyped = errorGroups
            .Where(x => x.ErrorType > 0)
            .OrderByDescending(x => x.Cnt)
            .ToList();
        var errorTotal = errorTyped.Sum(x => x.Cnt);
        var errorTypeShares = errorTyped
            .Take(6)
            .Select(x =>
            {
                var pct = errorTotal <= 0 ? 0 : (int)Math.Round(x.Cnt * 100.0 / errorTotal);
                return new ErrorTypeShareDto(
                    HomeworkLookupNames.MapErrorType(x.ErrorType),
                    x.Cnt,
                    pct);
            })
            .ToList();

        var ranked = errorTyped.Take(3).ToList();
        var maxCnt = ranked.Count == 0 ? 1 : ranked.Max(x => x.Cnt);
        var weakPointDetails = ranked.Select(x =>
        {
            var mastery = Math.Clamp(100 - (int)Math.Round(x.Cnt * 65.0 / maxCnt), 20, 85);
            var level = mastery < 45 ? "薄弱" : mastery < 70 ? "合格" : "良好";
            return new WeakPointDto(
                HomeworkLookupNames.MapErrorType(x.ErrorType),
                mastery,
                level);
        }).ToList();

        var weakPoints = weakPointDetails.Select(x => x.Name).ToList();
        var subjectLabel = filterSubject ?? "全部学科";
        var summary = BuildSummary(
            subjectLabel, homeworkCount, wrongCount, trainingCompleted, accuracyPercent, weakPoints);

        var accuracyTrend = BuildAccuracyTrend(weekStartCn, weekEndCn, doneHomeworks
            .Select(x => (x.At, x.TotalQuestions, x.CorrectCount))
            .ToList());

        var activities = await LoadRecentActivitiesAsync(studentId, filterSubject, ct);

        return new DashboardResponse(
            new DashboardStudentDto(
                student.NickName,
                student.Grade,
                HomeworkTutor.Application.Students.StudentSemester.Normalize(student.Semester)),
            new DashboardWeekDto(
                WeekLabel: weekLabel,
                WeekStart: weekStartCn,
                WeekEnd: weekEndCn,
                HomeworkCount: homeworkCount,
                WrongCount: wrongCount,
                TrainingCompleted: trainingCompleted,
                TrainingStarted: trainingStarted,
                TrainingCompletionRate: trainingRate,
                AccuracyPercent: accuracyPercent,
                TotalQuestions: totalQuestions,
                CorrectCount: correctCount,
                Subject: filterSubject,
                WeakPoints: weakPoints,
                WeakPointDetails: weakPointDetails,
                AccuracyTrend: accuracyTrend,
                ErrorTypeShares: errorTypeShares,
                Summary: summary,
                RecentActivities: activities));
    }

    public async Task<ActivityListResponse> ListActivitiesAsync(
        long studentId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 50 ? 20 : pageSize;

        var homeworks = await db.Queryable<Homework>()
            .Where(x => x.StudentId == studentId && x.Status == 2)
            .OrderBy(x => x.CompletedAt ?? x.SubmittedAt, OrderByType.Desc)
            .Take(100)
            .ToListAsync(ct);

        var unfinished = await db.Queryable<TrainingPlan>()
            .Where(x => x.StudentId == studentId && x.Status < 2)
            .OrderBy(x => x.CreatedAt, OrderByType.Desc)
            .Take(1)
            .ToListAsync(ct);

        var finishedTrainings = await db.Queryable<TrainingPlan>()
            .Where(x => x.StudentId == studentId
                        && x.Status == 2
                        && x.CompletedCount >= x.QuestionCount
                        && x.QuestionCount > 0)
            .OrderBy(x => x.CompletedAt ?? x.CreatedAt, OrderByType.Desc)
            .Take(100)
            .ToListAsync(ct);

        var highlightMap = await LoadHomeworkHighlightsAsync(homeworks.Select(h => h.Id).ToList(), ct);
        var trainCorrectMap = await LoadTrainingCorrectCountsAsync(
            finishedTrainings.Select(t => t.Id).ToList(), ct);

        var all = new List<DashboardActivityDto>(homeworks.Count + finishedTrainings.Count + unfinished.Count);
        all.AddRange(unfinished.Select(MapInProgressTraining));
        all.AddRange(homeworks.Select(h => MapHomeworkActivity(h, highlightMap)));
        all.AddRange(finishedTrainings.Select(t => MapFinishedTraining(t, trainCorrectMap)));

        var ordered = all.OrderByDescending(x => x.At).ToList();
        var total = ordered.Count;
        var items = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new ActivityListResponse(items, page, pageSize, total);
    }

    private async Task<int> CountTrainingAsync(
        long studentId,
        DateTime weekStartCn,
        string? filterSubject,
        bool completedOnly,
        CancellationToken ct)
    {
        if (filterSubject is null)
        {
            if (completedOnly)
            {
                return await db.Queryable<TrainingPlan>()
                    .Where(x => x.StudentId == studentId && x.Status == 2 && x.CompletedAt >= weekStartCn)
                    .CountAsync(ct);
            }

            return await db.Queryable<TrainingPlan>()
                .Where(x => x.StudentId == studentId
                            && x.CreatedAt >= weekStartCn
                            && x.Status >= 1
                            && x.Status != 3)
                .CountAsync(ct);
        }

        // 按关联作业学科过滤；无作业关联的训练不计入分科统计
        if (completedOnly)
        {
            return await db.Queryable<TrainingPlan, Homework>(
                    (t, h) => new JoinQueryInfos(JoinType.Inner, t.HomeworkId == h.Id))
                .Where((t, h) => t.StudentId == studentId
                                 && t.Status == 2
                                 && t.CompletedAt >= weekStartCn
                                 && h.Subject == filterSubject)
                .CountAsync(ct);
        }

        return await db.Queryable<TrainingPlan, Homework>(
                (t, h) => new JoinQueryInfos(JoinType.Inner, t.HomeworkId == h.Id))
            .Where((t, h) => t.StudentId == studentId
                             && t.CreatedAt >= weekStartCn
                             && t.Status >= 1
                             && t.Status != 3
                             && h.Subject == filterSubject)
            .CountAsync(ct);
    }

    private static IReadOnlyList<TrendPointDto> BuildAccuracyTrend(
        DateTime weekStart,
        DateTime weekEnd,
        IReadOnlyList<(DateTime At, int TotalQuestions, int CorrectCount)> done)
    {
        var byDay = done
            .GroupBy(x => AppClock.ToChina(x.At).Date)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var total = g.Sum(x => x.TotalQuestions);
                    var correct = g.Sum(x => x.CorrectCount);
                    var acc = total <= 0 ? 0 : (int)Math.Round(correct * 100.0 / total);
                    return (Accuracy: acc, Count: g.Count());
                });

        var list = new List<TrendPointDto>();
        for (var d = weekStart.Date; d <= weekEnd.Date; d = d.AddDays(1))
        {
            byDay.TryGetValue(d, out var v);
            list.Add(new TrendPointDto(
                $"{d.Month}/{d.Day}",
                d.ToString("yyyy-MM-dd"),
                v.Accuracy,
                v.Count));
        }

        return list;
    }

    private static string? NormalizeSubjectFilter(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject)) return null;
        var s = subject.Trim();
        if (s is "全部" or "all" or "All" or "*") return null;
        return Subjects.Normalize(s);
    }

    private static string BuildSummary(
        string subjectLabel,
        int homeworkCount,
        int wrongCount,
        int trainingCompleted,
        int accuracyPercent,
        IReadOnlyList<string> weakPoints)
    {
        if (homeworkCount == 0 && wrongCount == 0 && trainingCompleted == 0)
            return $"{subjectLabel}近 {RangeDays} 天暂无学习动态。拍一张作业开始分析，错题会自动沉淀到错题本。";

        var parts = new List<string>
        {
            $"{subjectLabel}近 {RangeDays} 天共分析 {homeworkCount} 次作业，正确率 {accuracyPercent}%，发现 {wrongCount} 道错题。"
        };

        if (weakPoints.Count > 0)
            parts.Add($"主要薄弱在{string.Join("、", weakPoints)}。");

        parts.Add($"已完成 {trainingCompleted} 次靶向训练。");

        if (weakPoints.Count > 0)
            parts.Add($"建议再做一次「{weakPoints[0]}」专项练习。");
        else if (wrongCount == 0 && homeworkCount > 0)
            parts.Add("错题很少，继续保持。");

        return string.Join(string.Empty, parts);
    }

    private async Task<IReadOnlyList<DashboardActivityDto>> LoadRecentActivitiesAsync(
        long studentId,
        string? filterSubject,
        CancellationToken ct)
    {
        const int maxItems = 5;

        List<TrainingPlan> inProgress;
        if (filterSubject is null)
        {
            inProgress = await db.Queryable<TrainingPlan>()
                .Where(x => x.StudentId == studentId && x.Status < 2)
                .OrderBy(x => x.CreatedAt, OrderByType.Desc)
                .Take(1)
                .ToListAsync(ct);
        }
        else
        {
            inProgress = await db.Queryable<TrainingPlan, Homework>(
                    (t, h) => new JoinQueryInfos(JoinType.Inner, t.HomeworkId == h.Id))
                .Where((t, h) => t.StudentId == studentId && t.Status < 2 && h.Subject == filterSubject)
                .OrderBy((t, h) => t.CreatedAt, OrderByType.Desc)
                .Take(1)
                .Select((t, h) => t)
                .ToListAsync(ct);
        }

        var slotsLeft = maxItems - inProgress.Count;

        var hwQ = db.Queryable<Homework>()
            .Where(x => x.StudentId == studentId && x.Status == 2);
        if (filterSubject is not null)
            hwQ = hwQ.Where(x => x.Subject == filterSubject);

        List<Homework> homeworks = slotsLeft <= 0
            ? []
            : await hwQ
                .OrderBy(x => x.CompletedAt ?? x.SubmittedAt, OrderByType.Desc)
                .Take(slotsLeft)
                .ToListAsync(ct);

        slotsLeft = maxItems - inProgress.Count - homeworks.Count;

        List<TrainingPlan> finishedTrainings;
        if (slotsLeft <= 0)
        {
            finishedTrainings = [];
        }
        else if (filterSubject is null)
        {
            finishedTrainings = await db.Queryable<TrainingPlan>()
                .Where(x => x.StudentId == studentId
                            && x.Status == 2
                            && x.CompletedCount >= x.QuestionCount
                            && x.QuestionCount > 0)
                .OrderBy(x => x.CompletedAt ?? x.CreatedAt, OrderByType.Desc)
                .Take(slotsLeft)
                .ToListAsync(ct);
        }
        else
        {
            finishedTrainings = await db.Queryable<TrainingPlan, Homework>(
                    (t, h) => new JoinQueryInfos(JoinType.Inner, t.HomeworkId == h.Id))
                .Where((t, h) => t.StudentId == studentId
                                 && t.Status == 2
                                 && t.CompletedCount >= t.QuestionCount
                                 && t.QuestionCount > 0
                                 && h.Subject == filterSubject)
                .OrderBy((t, h) => t.CompletedAt ?? t.CreatedAt, OrderByType.Desc)
                .Take(slotsLeft)
                .Select((t, h) => t)
                .ToListAsync(ct);
        }

        var highlightMap = await LoadHomeworkHighlightsAsync(homeworks.Select(h => h.Id).ToList(), ct);
        var trainCorrectMap = await LoadTrainingCorrectCountsAsync(
            finishedTrainings.Select(t => t.Id).ToList(), ct);

        var list = new List<DashboardActivityDto>(maxItems);
        list.AddRange(inProgress.Select(MapInProgressTraining));
        list.AddRange(homeworks.Select(h => MapHomeworkActivity(h, highlightMap)));
        list.AddRange(finishedTrainings.Select(t => MapFinishedTraining(t, trainCorrectMap)));
        return list;
    }

    private DashboardActivityDto MapHomeworkActivity(
        Homework h,
        IReadOnlyDictionary<long, List<string>> highlightMap)
    {
        var at = h.CompletedAt ?? h.SubmittedAt;
        var name = string.IsNullOrWhiteSpace(h.Title) ? h.Subject : h.Title!.Trim();
        var total = h.TotalQuestions;
        var correct = h.CorrectCount;
        var wrong = h.WrongCount;
        var accuracy = total <= 0 ? 0 : (int)Math.Round(correct * 100.0 / total);
        highlightMap.TryGetValue(h.Id, out var highlights);
        highlights ??= [];

        var meta = wrong == 0 && total > 0
            ? $"{FormatRelative(at)} · 全对 · 正确率 {accuracy}%"
            : $"{FormatRelative(at)} · {h.Subject} · 共 {total} 题";

        return new DashboardActivityDto(
            "homework",
            name,
            meta,
            at,
            h.Id,
            total,
            correct,
            wrong,
            accuracy,
            highlights,
            h.Subject);
    }

    private DashboardActivityDto MapInProgressTraining(TrainingPlan t)
    {
        var at = t.CreatedAt;
        return new DashboardActivityDto(
            "training",
            "训练进行中",
            $"{FormatRelative(at)} · {t.Title} · 已做 {t.CompletedCount}/{t.QuestionCount}",
            at,
            t.Id,
            t.QuestionCount,
            null,
            null,
            null,
            null,
            null);
    }

    private DashboardActivityDto MapFinishedTraining(
        TrainingPlan t,
        IReadOnlyDictionary<long, int> trainCorrectMap)
    {
        var at = t.CompletedAt ?? t.CreatedAt;
        trainCorrectMap.TryGetValue(t.Id, out var correct);
        var accuracy = t.QuestionCount > 0
            ? (int)Math.Round(correct * 100.0 / t.QuestionCount)
            : 0;

        return new DashboardActivityDto(
            "training",
            t.Title,
            $"{FormatRelative(at)} · 完成 {t.CompletedCount}/{t.QuestionCount}",
            at,
            t.Id,
            t.QuestionCount,
            correct,
            t.QuestionCount - correct,
            accuracy,
            null,
            null);
    }

    private async Task<Dictionary<long, List<string>>> LoadHomeworkHighlightsAsync(
        IReadOnlyList<long> homeworkIds,
        CancellationToken ct)
    {
        var map = new Dictionary<long, List<string>>();
        if (homeworkIds.Count == 0) return map;

        var rows = await db.Queryable<WrongQuestion, Diagnosis>(
                (w, d) => new JoinQueryInfos(JoinType.Left, w.QuestionId == d.QuestionId))
            .Where((w, d) => homeworkIds.Contains(w.HomeworkId) && d.ErrorType > 0)
            .Select((w, d) => new { w.HomeworkId, d.ErrorType })
            .ToListAsync(ct);

        foreach (var g in rows.GroupBy(x => x.HomeworkId))
        {
            var names = g
                .GroupBy(x => x.ErrorType)
                .OrderByDescending(x => x.Count())
                .Take(2)
                .Select(x => HomeworkLookupNames.MapErrorType(x.Key))
                .ToList();
            map[g.Key] = names;
        }

        return map;
    }

    private async Task<Dictionary<long, int>> LoadTrainingCorrectCountsAsync(
        IReadOnlyList<long> planIds,
        CancellationToken ct)
    {
        var map = new Dictionary<long, int>();
        if (planIds.Count == 0) return map;

        var correctRows = await db.Queryable<TrainingPlanItem>()
            .Where(i => planIds.Contains(i.TrainingPlanId) && i.IsCorrect == true)
            .GroupBy(i => i.TrainingPlanId)
            .Select(i => new { PlanId = i.TrainingPlanId, Cnt = SqlFunc.AggregateCount(i.Id) })
            .ToListAsync(ct);
        foreach (var row in correctRows)
            map[row.PlanId] = row.Cnt;
        return map;
    }

    private static string FormatRelative(DateTime atUtc)
    {
        var cn = AppClock.ToChina(atUtc);
        var today = AppClock.ChinaNow.Date;
        if (cn.Date == today) return $"今天 {cn:HH:mm}";
        if (cn.Date == today.AddDays(-1)) return "昨天";
        return $"{cn.Month}/{cn.Day}";
    }
}
