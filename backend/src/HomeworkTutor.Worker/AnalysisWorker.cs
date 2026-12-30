using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Training;
using HomeworkTutor.Application.Vector;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Infrastructure.Analysis;
using HomeworkTutor.Infrastructure.Queue;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Worker;

/// <summary>按引擎消费分析队列的公共实现。</summary>
public abstract class AnalysisWorkerBase(
    AnalysisEngine engine,
    IServiceProvider serviceProvider,
    ILogger logger,
    IConfiguration configuration,
    IHostEnvironment hostEnvironment,
    IOptions<AnalysisQueueOptions> queueOptions) : BackgroundService
{
    protected AnalysisEngine Engine { get; } = engine;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lane = queueOptions.Value.Lane(Engine);
        var concurrency = Math.Clamp(lane.Concurrency, 1, 16);
        var enabled = configuration.GetValue("Cursor:Enabled", false);
        var keyLen = (configuration["Cursor:ApiKey"] ?? "").Length;
        logger.LogInformation(
            "{Worker} started. Engine={Engine}, Env={Env}, Concurrency={Concurrency}, Cursor.Enabled={Enabled}, ApiKeyLength={Len}",
            GetType().Name,
            Engine,
            hostEnvironment.EnvironmentName,
            concurrency,
            enabled,
            keyLen);

        var workers = Enumerable.Range(0, concurrency)
            .Select(i => RunConsumerLoopAsync(i, stoppingToken))
            .ToArray();
        await Task.WhenAll(workers);
    }

    private async Task RunConsumerLoopAsync(int workerIndex, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            AnalysisQueueMessage? msg = null;
            try
            {
                using var scope = serviceProvider.CreateScope();
                var consumer = scope.ServiceProvider.GetRequiredService<IAnalysisQueueConsumer>();
                msg = await consumer.DequeueAsync(Engine, stoppingToken);
                if (msg is null)
                {
                    await Task.Delay(500, stoppingToken);
                    continue;
                }

                var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
                var tasks = await db.Queryable<AnalysisTask>()
                    .Where(x => x.Id == msg.TaskId)
                    .Take(1)
                    .ToListAsync(stoppingToken);
                if (tasks.Count == 0 || tasks[0].Status is not (0 or 1))
                {
                    await consumer.AckAsync(msg, stoppingToken);
                    continue;
                }

                // 引擎不匹配则 ACK 并跳过（不应发生；防止误投）
                if (AnalysisEngineExtensions.Parse(tasks[0].Engine) != Engine)
                {
                    logger.LogWarning(
                        "{Worker}#{Index} 跳过引擎不匹配任务 taskId={TaskId} taskEngine={TaskEngine} workerEngine={Engine}",
                        GetType().Name, workerIndex, msg.TaskId, tasks[0].Engine, Engine);
                    await consumer.AckAsync(msg, stoppingToken);
                    continue;
                }

                if (tasks[0].Status == 0)
                {
                    var claimed = await db.Updateable<AnalysisTask>()
                        .SetColumns(x => new AnalysisTask
                        {
                            Status = 1,
                            StartedAt = AppClock.ChinaNow,
                            Stage = "ocr",
                            Progress = 10
                        })
                        .Where(x => x.Id == msg.TaskId && x.Status == 0)
                        .ExecuteCommandAsync(stoppingToken);
                    if (claimed == 0)
                    {
                        await consumer.AckAsync(msg, stoppingToken);
                        continue;
                    }
                    tasks = await db.Queryable<AnalysisTask>()
                        .Where(x => x.Id == msg.TaskId)
                        .Take(1)
                        .ToListAsync(stoppingToken);
                }

                var analysisService = scope.ServiceProvider.GetRequiredService<IHomeworkAnalysisService>();
                var cropService = scope.ServiceProvider.GetRequiredService<IQuestionDiagramCropService>();
                var variantPrep = scope.ServiceProvider.GetRequiredService<ITrainingVariantPrepService>();
                var analysisQuota = scope.ServiceProvider.GetRequiredService<IAnalysisQuotaService>();
                var admission = scope.ServiceProvider.GetRequiredService<IAnalysisAdmissionService>();
                var embeddingIndexer = scope.ServiceProvider.GetRequiredService<IQuestionEmbeddingIndexer>();

                logger.LogInformation(
                    "{Worker}#{Index} 开始分析 engine={Engine} taskId={TaskId} homeworkId={HomeworkId}",
                    GetType().Name, workerIndex, Engine, msg.TaskId, msg.HomeworkId);

                await ProcessTaskAsync(
                    db, analysisService, cropService, variantPrep, analysisQuota, admission,
                    embeddingIndexer, tasks[0], stoppingToken);

                await consumer.AckAsync(msg, stoppingToken);
            }
            catch (Exception ex) when (ex is OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "{Worker}#{Index} loop error taskId={TaskId}", GetType().Name, workerIndex, msg?.TaskId);
                if (msg is not null)
                {
                    try
                    {
                        using var scope = serviceProvider.CreateScope();
                        var consumer = scope.ServiceProvider.GetRequiredService<IAnalysisQueueConsumer>();
                        await consumer.AckAsync(msg, CancellationToken.None);
                    }
                    catch { /* ignore */ }
                }
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }

    private async Task ProcessTaskAsync(
        ISqlSugarClient db,
        IHomeworkAnalysisService analysisService,
        IQuestionDiagramCropService cropService,
        ITrainingVariantPrepService variantPrep,
        IAnalysisQuotaService analysisQuota,
        IAnalysisAdmissionService admission,
        IQuestionEmbeddingIndexer embeddingIndexer,
        AnalysisTask task,
        CancellationToken ct)
    {
        long? reservedStudentId = null;
        var taskEngine = AnalysisEngineExtensions.Parse(task.Engine);
        try
        {
            task.Stage = "ocr";
            task.Progress = 20;
            task.ErrorMessage = null;
            await db.Updateable(task)
                .UpdateColumns(x => new { x.Stage, x.Progress, x.ErrorMessage })
                .ExecuteCommandAsync(ct);

            await Task.Delay(TimeSpan.FromMilliseconds(200), ct);

            task.Stage = "judging";
            task.Progress = 60;
            await db.Updateable(task).UpdateColumns(x => new { x.Stage, x.Progress }).ExecuteCommandAsync(ct);

            var homeworks = await db.Queryable<Homework>()
                .Where(x => x.Id == task.HomeworkId)
                .Take(1)
                .ToListAsync(ct);

            if (homeworks.Count == 0)
                throw new InvalidOperationException($"Homework {task.HomeworkId} 不存在");

            var homework = homeworks[0];
            reservedStudentId = homework.StudentId;
            var images = await db.Queryable<HomeworkImage>()
                .Where(x => x.HomeworkId == task.HomeworkId)
                .OrderBy(x => x.SortOrder)
                .ToListAsync(ct);

            if (images.Count == 0)
                throw new InvalidOperationException("作业没有可分析的文件");

            var students = await db.Queryable<Student>()
                .Where(x => x.Id == homework.StudentId)
                .Take(1)
                .ToListAsync(ct);

            var grade = students.Count > 0 ? students[0].Grade : (byte)5;
            var semester = students.Count > 0
                ? HomeworkTutor.Application.Students.StudentSemester.Normalize(students[0].Semester)
                : HomeworkTutor.Application.Students.StudentSemester.Detect(DateTime.Now);

            task.Stage = images.Count > 1 ? $"page:0/{images.Count}" : "judging";
            task.Progress = 25;
            await db.Updateable(task).UpdateColumns(x => new { x.Stage, x.Progress }).ExecuteCommandAsync(ct);

            var analysisContext = new HomeworkAnalysisContext(
                task.HomeworkId,
                homework.Title,
                grade,
                homework.Subject,
                images.Select(x => new HomeworkImageRef(x.OssKey, x.SortOrder)).ToList(),
                homework.StudentId,
                students.Count > 0 ? students[0].UserId : null,
                semester,
                taskEngine,
                ReportProgress: async (report, token) =>
                {
                    task.Stage = report.Stage;
                    task.Progress = report.Progress;
                    await db.Updateable(task)
                        .UpdateColumns(x => new { x.Stage, x.Progress })
                        .ExecuteCommandAsync(token);
                });

            var result = await analysisService.AnalyzeAsync(analysisContext, ct);
            if (result.Questions.Count == 0)
                throw new InvalidOperationException("分析结果为空");

            result = await cropService.AttachCropsAsync(
                homework.StudentId, analysisContext.Images, result, ct);

            logger.LogInformation(
                "作业分析完成 engine={Engine} homeworkId={HomeworkId} provider={Provider} questionCount={Count}",
                taskEngine, task.HomeworkId, result.Provider, result.Questions.Count);

            await HomeworkResultPersister.PersistAsync(db, task.HomeworkId, homework.StudentId, result, ct);

            task.Status = 4;
            task.Progress = 100;
            task.Stage = "done";
            task.CompletedAt = AppClock.ChinaNow;
            await db.Updateable(task)
                .UpdateColumns(x => new { x.Status, x.Progress, x.Stage, x.CompletedAt })
                .ExecuteCommandAsync(ct);

            try
            {
                await embeddingIndexer.IndexHomeworkQuestionsAsync(task.HomeworkId, ct);
            }
            catch (Exception embEx)
            {
                logger.LogWarning(embEx, "题向量写入失败 homeworkId={HomeworkId}", task.HomeworkId);
            }

            try
            {
                await variantPrep.EnsureQueuedOrRunAsync(task.HomeworkId, homework.StudentId, ct);
            }
            catch (Exception prepEx)
            {
                logger.LogWarning(prepEx, "变式预生成入队失败 homeworkId={HomeworkId}", task.HomeworkId);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "作业分析失败 engine={Engine} homeworkId={HomeworkId} taskId={TaskId}",
                taskEngine, task.HomeworkId, task.Id);

            task.Status = 5;
            task.Stage = "failed";
            task.Progress = 100;
            task.ErrorMessage = Truncate(ex.Message, 500);
            task.CompletedAt = AppClock.ChinaNow;
            await db.Updateable(task)
                .UpdateColumns(x => new { x.Status, x.Stage, x.Progress, x.ErrorMessage, x.CompletedAt })
                .ExecuteCommandAsync(CancellationToken.None);

            var failedRows = await db.Updateable<Homework>()
                .SetColumns(x => new Homework { Status = 3, CompletedAt = AppClock.ChinaNow })
                .Where(x => x.Id == task.HomeworkId && x.Status == 1)
                .ExecuteCommandAsync(CancellationToken.None);

            if (failedRows > 0 && reservedStudentId is long sid)
            {
                try
                {
                    await analysisQuota.ReleaseAsync(sid, CancellationToken.None);
                }
                catch (Exception releaseEx)
                {
                    logger.LogWarning(releaseEx, "分析失败后退回次数失败 studentId={StudentId}", sid);
                }
            }
        }
        finally
        {
            try
            {
                await admission.ReleaseInFlightAsync(taskEngine, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "释放分析在途失败 engine={Engine} taskId={TaskId}", taskEngine, task.Id);
            }
        }
    }

    private static string Truncate(string message, int max)
        => message.Length <= max ? message : message[..max];
}

public sealed class CursorAnalysisWorker(
    IServiceProvider serviceProvider,
    ILogger<CursorAnalysisWorker> logger,
    IConfiguration configuration,
    IHostEnvironment hostEnvironment,
    IOptions<AnalysisQueueOptions> queueOptions)
    : AnalysisWorkerBase(
        AnalysisEngine.Cursor,
        serviceProvider,
        logger,
        configuration,
        hostEnvironment,
        queueOptions);

public sealed class PersonalAnalysisWorker(
    IServiceProvider serviceProvider,
    ILogger<PersonalAnalysisWorker> logger,
    IConfiguration configuration,
    IHostEnvironment hostEnvironment,
    IOptions<AnalysisQueueOptions> queueOptions)
    : AnalysisWorkerBase(
        AnalysisEngine.Personal,
        serviceProvider,
        logger,
        configuration,
        hostEnvironment,
        queueOptions);
