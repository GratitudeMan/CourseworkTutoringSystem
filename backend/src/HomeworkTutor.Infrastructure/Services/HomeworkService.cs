using HomeworkTutor.Application.Common;
using HomeworkTutor.Application.Homework;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Infrastructure.Analysis;
using Microsoft.Extensions.Options;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Services;

public class HomeworkService(
    ISqlSugarClient db,
    IOptions<StorageOptions> storageOptions,
    IAnalysisQuotaService analysisQuota,
    IAnalysisAdmissionService admission,
    IAnalysisQueuePublisher analysisQueue) : IHomeworkService
{
    public async Task<CreateHomeworkResponse> CreateAsync(long studentId, CreateHomeworkRequest request, CancellationToken ct)
    {
        if (request.Images is null || request.Images.Count == 0)
            throw new ArgumentException("请先上传作业图片或文件");

        await analysisQuota.EnsureCanUploadAsync(studentId, 1, ct);
        var engine = await analysisQuota.ResolveEngineAsync(studentId, ct);
        await admission.AdmitAsync(engine, ct);
        await analysisQuota.ReserveAsync(studentId, ct);

        var now = AppClock.ChinaNow;
        long homeworkId = 0;
        long taskId = 0;
        var admitted = true;

        try
        {
            var tran = await db.Ado.UseTranAsync(async () =>
            {
                var homework = new Homework
                {
                    StudentId = studentId,
                    SourceType = request.SourceType,
                    Subject = Subjects.Normalize(request.Subject),
                    Title = request.Title,
                    Status = 1,
                    SubmittedAt = now,
                    CreatedAt = now
                };

                homeworkId = await db.Insertable(homework).ExecuteReturnBigIdentityAsync();

                var images = request.Images.Select(x => new HomeworkImage
                {
                    HomeworkId = homeworkId,
                    OssKey = x.OssKey,
                    OssUrl = $"/uploads/{x.OssKey.TrimStart('/')}",
                    SortOrder = x.SortOrder,
                    CreatedAt = now
                }).ToList();

                if (images.Count > 0)
                    await db.Insertable(images).ExecuteCommandAsync();

                var task = new AnalysisTask
                {
                    HomeworkId = homeworkId,
                    Status = 0,
                    Progress = 0,
                    Stage = "queued",
                    Engine = (byte)engine,
                    EngineProvider = engine == AnalysisEngine.Personal ? "personal" : "cursor",
                    CreatedAt = now
                };

                taskId = await db.Insertable(task).ExecuteReturnBigIdentityAsync();
            });

            if (!tran.IsSuccess)
                throw tran.ErrorException
                      ?? new InvalidOperationException(tran.ErrorMessage ?? "创建作业失败");

            try
            {
                await analysisQueue.EnqueueAsync(taskId, homeworkId, engine, ct);
            }
            catch
            {
                // 入队失败：任务仍在 DB Status=0，Worker 可 DB 补偿或下次 requeue；不回滚作业
            }
        }
        catch
        {
            if (admitted)
            {
                try { await admission.ReleaseInFlightAsync(engine, ct); } catch { /* ignore */ }
            }
            await analysisQuota.ReleaseAsync(studentId, ct);
            throw;
        }

        return new CreateHomeworkResponse(homeworkId, taskId, MapTaskStatus(0, "queued"));
    }

    public async Task<CreateHomeworkResponse> RetryAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var homeworks = await db.Queryable<Homework>()
            .Where(x => x.Id == homeworkId && x.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (homeworks.Count == 0)
            throw new InvalidOperationException("作业不存在");

        var homework = homeworks[0];
        if (homework.Status != 3)
            throw new InvalidOperationException("仅失败的作业可重新提交分析");

        var hasImages = await db.Queryable<HomeworkImage>()
            .Where(x => x.HomeworkId == homeworkId)
            .AnyAsync(ct);
        if (!hasImages)
            throw new InvalidOperationException("作业图片已丢失，请重新上传");

        await analysisQuota.EnsureCanUploadAsync(studentId, 1, ct);
        var engine = await analysisQuota.ResolveEngineAsync(studentId, ct);
        await admission.AdmitAsync(engine, ct);
        await analysisQuota.ReserveAsync(studentId, ct);

        var now = AppClock.ChinaNow;
        long taskId = 0;
        var admitted = true;

        try
        {
            var tran = await db.Ado.UseTranAsync(async () =>
            {
                // 取消仍在排队/执行中的旧任务，避免双跑
                await db.Updateable<AnalysisTask>()
                    .SetColumns(x => new AnalysisTask
                    {
                        Status = 5,
                        Stage = "failed",
                        Progress = 100,
                        ErrorMessage = "已取消：用户重新提交分析",
                        CompletedAt = now
                    })
                    .Where(x => x.HomeworkId == homeworkId && (x.Status == 0 || x.Status == 1))
                    .ExecuteCommandAsync(ct);

                // 清理上次失败残留题目（通常为空）
                var questionIds = await db.Queryable<Question>()
                    .Where(x => x.HomeworkId == homeworkId)
                    .Select(x => x.Id)
                    .ToListAsync(ct);
                if (questionIds.Count > 0)
                {
                    await db.Deleteable<Diagnosis>()
                        .Where(x => questionIds.Contains(x.QuestionId))
                        .ExecuteCommandAsync(ct);
                    await db.Deleteable<WrongQuestion>()
                        .Where(x => x.HomeworkId == homeworkId)
                        .ExecuteCommandAsync(ct);
                    await db.Deleteable<Question>()
                        .Where(x => x.HomeworkId == homeworkId)
                        .ExecuteCommandAsync(ct);
                }

                await db.Updateable<Homework>()
                    .SetColumns(x => new Homework
                    {
                        Status = 1,
                        TotalQuestions = 0,
                        CorrectCount = 0,
                        WrongCount = 0,
                        CompletedAt = null
                    })
                    .Where(x => x.Id == homeworkId)
                    .ExecuteCommandAsync(ct);

                var task = new AnalysisTask
                {
                    HomeworkId = homeworkId,
                    Status = 0,
                    Progress = 0,
                    Stage = "queued",
                    Engine = (byte)engine,
                    EngineProvider = engine == AnalysisEngine.Personal ? "personal" : "cursor",
                    CreatedAt = now
                };
                taskId = await db.Insertable(task).ExecuteReturnBigIdentityAsync();
            });

            if (!tran.IsSuccess)
                throw tran.ErrorException
                      ?? new InvalidOperationException(tran.ErrorMessage ?? "重新提交失败");

            try
            {
                await analysisQueue.EnqueueAsync(taskId, homeworkId, engine, ct);
            }
            catch
            {
                // 入队失败：任务仍在 DB，可由 Worker 补偿
            }
        }
        catch
        {
            if (admitted)
            {
                try { await admission.ReleaseInFlightAsync(engine, ct); } catch { /* ignore */ }
            }
            await analysisQuota.ReleaseAsync(studentId, ct);
            throw;
        }

        return new CreateHomeworkResponse(homeworkId, taskId, MapTaskStatus(0, "queued"));
    }

    public async Task<HomeworkListResponse> ListAsync(
        long studentId,
        int page,
        int pageSize,
        string? subject,
        CancellationToken ct)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;
        var normalizedSubject = string.IsNullOrWhiteSpace(subject)
            ? null
            : Subjects.Normalize(subject);

        var query = db.Queryable<Homework>().Where(x => x.StudentId == studentId);
        if (normalizedSubject is not null)
            query = query.Where(x => x.Subject == normalizedSubject);

        RefAsync<int> total = 0;
        var rows = await query
            .OrderBy(x => x.SubmittedAt, OrderByType.Desc)
            .Select(x => new
            {
                x.Id,
                x.Title,
                x.Subject,
                x.SourceType,
                x.Status,
                x.TotalQuestions,
                x.CorrectCount,
                x.WrongCount,
                x.SubmittedAt,
                x.CompletedAt
            })
            .ToPageListAsync(page, pageSize, total, ct);

        var homeworkIds = rows.Select(x => x.Id).ToList();
        Dictionary<long, AnalysisTask> latestTasks = new();
        if (homeworkIds.Count > 0)
        {
            var tasks = await db.Queryable<AnalysisTask>()
                .Where(x => homeworkIds.Contains(x.HomeworkId))
                .OrderBy(x => x.Id, OrderByType.Desc)
                .ToListAsync(ct);
            foreach (var t in tasks)
            {
                if (!latestTasks.ContainsKey(t.HomeworkId))
                    latestTasks[t.HomeworkId] = t;
            }
        }

        var items = rows.Select(x =>
        {
            latestTasks.TryGetValue(x.Id, out var task);
            var status = ResolveListStatus(x.Status, task);
            return new HomeworkListItemDto(
                x.Id,
                x.Title,
                x.Subject,
                x.SourceType,
                status,
                x.TotalQuestions,
                x.CorrectCount,
                x.WrongCount,
                x.SubmittedAt,
                x.CompletedAt,
                task?.Stage,
                task?.Progress ?? 0,
                task is { Status: 5 } ? task.ErrorMessage : null,
                task?.Id);
        }).ToList();

        return new HomeworkListResponse(items, page, pageSize, total);
    }

    public async Task<AnalysisTaskStatusResponse?> GetTaskStatusAsync(long taskId, CancellationToken ct)
    {
        var tasks = await db.Queryable<AnalysisTask>()
            .Where(x => x.Id == taskId)
            .Take(1)
            .ToListAsync(ct);

        if (tasks.Count == 0) return null;

        var task = tasks[0];
        return new AnalysisTaskStatusResponse(
            task.Id,
            MapTaskStatus(task.Status, task.Stage),
            task.Progress,
            task.Stage,
            task.HomeworkId,
            task.ErrorMessage);
    }

    public async Task<AnalysisTaskStatusResponse?> GetLatestTaskByHomeworkAsync(
        long homeworkId,
        long studentId,
        CancellationToken ct)
    {
        var owned = await db.Queryable<Homework>()
            .Where(x => x.Id == homeworkId && x.StudentId == studentId)
            .AnyAsync(ct);
        if (!owned) return null;

        var tasks = await db.Queryable<AnalysisTask>()
            .Where(x => x.HomeworkId == homeworkId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(1)
            .ToListAsync(ct);
        if (tasks.Count == 0) return null;

        return await GetTaskStatusAsync(tasks[0].Id, ct);
    }

    public async Task<HomeworkDetailResponse?> GetDetailAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var homeworks = await db.Queryable<Homework>()
            .Where(x => x.Id == homeworkId && x.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);

        if (homeworks.Count == 0) return null;

        var homework = homeworks[0];
        var images = await db.Queryable<HomeworkImage>()
            .Where(x => x.HomeworkId == homeworkId)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(ct);

        var questions = await db.Queryable<Question>()
            .Where(x => x.HomeworkId == homeworkId)
            .OrderBy(x => x.QuestionNo)
            .ToListAsync(ct);

        var questionIds = questions.Select(x => x.Id).ToList();
        var diagnoses = questionIds.Count == 0
            ? []
            : await db.Queryable<Diagnosis>().Where(x => questionIds.Contains(x.QuestionId)).ToListAsync(ct);

        var diagnosisMap = diagnoses.ToDictionary(x => x.QuestionId);

        AnalysisTask? latestTask = null;
        var latestTasks = await db.Queryable<AnalysisTask>()
            .Where(x => x.HomeworkId == homeworkId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(1)
            .ToListAsync(ct);
        if (latestTasks.Count > 0) latestTask = latestTasks[0];

        var status = ResolveListStatus(homework.Status, latestTask);

        return new HomeworkDetailResponse(
            homework.Id,
            homework.Title,
            homework.Subject,
            homework.SourceType,
            status,
            homework.TotalQuestions,
            homework.CorrectCount,
            homework.WrongCount,
            homework.SubmittedAt,
            homework.CompletedAt,
            images.Select(x => new HomeworkImageDto(x.OssKey, x.SortOrder)).ToList(),
            questions.Select(q =>
            {
                diagnosisMap.TryGetValue(q.Id, out var diagnosis);
                var solution = DiagnosisDetailJson.Parse(diagnosis?.DetailJson);
                DiagnosisDto? diagnosisDto = diagnosis is null
                    ? null
                    : new DiagnosisDto(
                        diagnosis.ErrorType,
                        MapErrorTypeName(diagnosis.ErrorType),
                        diagnosis.Summary,
                        diagnosis.Confidence,
                        solution);

                return new QuestionResultDto(
                    q.Id,
                    q.QuestionNo,
                    q.QuestionType,
                    q.Stem,
                    q.StudentAnswer,
                    q.StandardAnswer,
                    q.IsCorrect,
                    q.JudgeMode,
                    diagnosisDto,
                    solution,
                    q.ManualConfirmed,
                    QuestionImageRegion.ToPublicUrl(q.ImageRegionJson, storageOptions.Value.PublicUrlPrefix));
            }).ToList(),
            latestTask is { Status: 5 } ? latestTask.ErrorMessage : null,
            latestTask?.Stage,
            latestTask?.Id);
    }

    public async Task<bool> DeleteAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var owned = await db.Queryable<Homework>()
            .Where(x => x.Id == homeworkId && x.StudentId == studentId)
            .AnyAsync(ct);
        if (!owned) return false;

        var tran = await db.Ado.UseTranAsync(async () =>
        {
            var questionIds = await db.Queryable<Question>()
                .Where(x => x.HomeworkId == homeworkId)
                .Select(x => x.Id)
                .ToListAsync(ct);

            if (questionIds.Count > 0)
            {
                var sessionIds = await db.Queryable<ChatSession>()
                    .Where(x => x.QuestionId != null && questionIds.Contains(x.QuestionId!.Value))
                    .Select(x => x.Id)
                    .ToListAsync(ct);

                if (sessionIds.Count > 0)
                {
                    await db.Deleteable<ChatMessage>()
                        .Where(x => sessionIds.Contains(x.SessionId))
                        .ExecuteCommandAsync(ct);
                    await db.Deleteable<ChatSession>()
                        .Where(x => sessionIds.Contains(x.Id))
                        .ExecuteCommandAsync(ct);
                }

                await db.Deleteable<Diagnosis>()
                    .Where(x => questionIds.Contains(x.QuestionId))
                    .ExecuteCommandAsync(ct);

                var idList = string.Join(",", questionIds);
                await db.Ado.ExecuteCommandAsync(
                    $"DELETE FROM QuestionKnowledgePoints WHERE QuestionId IN ({idList})");
                await db.Ado.ExecuteCommandAsync(
                    $"DELETE FROM QuestionContributions WHERE HomeworkId = @hid OR InstanceQuestionId IN ({idList})",
                    new SugarParameter("@hid", homeworkId));
            }
            else
            {
                await db.Ado.ExecuteCommandAsync(
                    "DELETE FROM QuestionContributions WHERE HomeworkId = @hid",
                    new SugarParameter("@hid", homeworkId));
            }

            await db.Deleteable<WrongQuestion>()
                .Where(x => x.HomeworkId == homeworkId)
                .ExecuteCommandAsync(ct);

            // Clear FK children before deleting Homework
            await db.Deleteable<TrainingVariantPrepJob>()
                .Where(x => x.HomeworkId == homeworkId)
                .ExecuteCommandAsync(ct);

            await db.Updateable<TrainingPlan>()
                .SetColumns(x => x.HomeworkId == null)
                .Where(x => x.HomeworkId == homeworkId)
                .ExecuteCommandAsync(ct);

            await db.Deleteable<AnalysisTask>()
                .Where(x => x.HomeworkId == homeworkId)
                .ExecuteCommandAsync(ct);
            await db.Deleteable<Question>()
                .Where(x => x.HomeworkId == homeworkId)
                .ExecuteCommandAsync(ct);
            await db.Deleteable<HomeworkImage>()
                .Where(x => x.HomeworkId == homeworkId)
                .ExecuteCommandAsync(ct);
            await db.Deleteable<Homework>()
                .Where(x => x.Id == homeworkId && x.StudentId == studentId)
                .ExecuteCommandAsync(ct);
        });

        if (!tran.IsSuccess)
        {
            throw tran.ErrorException
                  ?? new InvalidOperationException(tran.ErrorMessage ?? "删除作业失败");
        }

        return true;
    }

    private static string ResolveListStatus(byte homeworkStatus, AnalysisTask? task)
    {
        if (homeworkStatus == 2) return "done";
        if (homeworkStatus == 3) return "failed";
        if (task is not null)
            return MapTaskStatus(task.Status, task.Stage);
        return MapHomeworkStatus(homeworkStatus);
    }

    private static string MapTaskStatus(byte status, string? stage) => status switch
    {
        4 => "done",
        5 => "failed",
        0 when string.Equals(stage, "queued", StringComparison.OrdinalIgnoreCase) => "queued",
        _ => "processing"
    };

    private static string MapHomeworkStatus(byte status) => status switch
    {
        2 => "done",
        3 => "failed",
        1 => "processing",
        _ => "pending"
    };

    private static string MapErrorTypeName(byte errorType) => HomeworkLookupNames.MapErrorType(errorType);
}
