using HomeworkTutor.Application.Vector;

using HomeworkTutor.Infrastructure.Vector;

using Microsoft.Extensions.Options;



namespace HomeworkTutor.Worker;



public class PublicQuestionIndexJob(

    IServiceProvider serviceProvider,

    IOptions<VectorIndexOptions> options,

    ILogger<PublicQuestionIndexJob> logger) : BackgroundService

{

    private DateOnly? _lastRunDate;



    protected override async Task ExecuteAsync(CancellationToken stoppingToken)

    {

        logger.LogInformation(

            "PublicQuestionIndexJob 已启动，每日 UTC {Hour}:00 同步公共题向量到 SQL Server QuestionEmbeddings",

            options.Value.DailyRunHourUtc);



        while (!stoppingToken.IsCancellationRequested)

        {

            try

            {

                // 调度仍按 UTC 整点，避免夏令/配置歧义；业务库时间与此无关

                var nowUtc = DateTime.UtcNow;

                if (nowUtc.Hour == options.Value.DailyRunHourUtc

                    && _lastRunDate != DateOnly.FromDateTime(nowUtc))

                {

                    using var scope = serviceProvider.CreateScope();

                    var indexService = scope.ServiceProvider.GetRequiredService<IPublicQuestionIndexService>();

                    var result = await indexService.RunDailySyncAsync(stoppingToken);

                    _lastRunDate = DateOnly.FromDateTime(nowUtc);

                    logger.LogInformation(

                        "SQL 向量索引完成: total={Total}, success={Success}, failed={Failed}, skipped={Skipped}",

                        result.Total, result.Success, result.Failed, result.Skipped);

                }

            }

            catch (Exception ex) when (ex is not OperationCanceledException)

            {

                logger.LogError(ex, "PublicQuestionIndexJob 执行失败");

            }



            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

        }

    }

}


