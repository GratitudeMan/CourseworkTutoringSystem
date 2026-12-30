using HomeworkTutor.Application.Training;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Hosting;
using SqlSugar;

namespace HomeworkTutor.Worker;

/// <summary>轮询 TrainingVariantPrepJobs（Status=0）执行变式预生成。</summary>
public sealed class VariantPrepWorker(
    IServiceProvider serviceProvider,
    ILogger<VariantPrepWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("VariantPrepWorker started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
                var prep = scope.ServiceProvider.GetRequiredService<ITrainingVariantPrepService>();

                var jobs = await db.Queryable<TrainingVariantPrepJob>()
                    .Where(x => x.Status == 0)
                    .OrderBy(x => x.CreatedAt)
                    .Take(1)
                    .ToListAsync(stoppingToken);

                if (jobs.Count == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                var job = jobs[0];
                logger.LogInformation(
                    "开始变式预生成 jobId={JobId} homeworkId={HomeworkId}",
                    job.Id, job.HomeworkId);
                await prep.RunAsync(job.HomeworkId, job.StudentId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "VariantPrepWorker 循环异常");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
