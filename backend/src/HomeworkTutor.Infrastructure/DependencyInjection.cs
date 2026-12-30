using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.OfficialAccount;
using HomeworkTutor.Application.Chat;
using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Reports;
using HomeworkTutor.Application.Students;
using HomeworkTutor.Application.Training;
using HomeworkTutor.Application.Vector;
using HomeworkTutor.Infrastructure.Analysis;
using HomeworkTutor.Infrastructure.Auth;
using HomeworkTutor.Application.Llm;
using HomeworkTutor.Infrastructure.Chat;
using HomeworkTutor.Infrastructure.Llm;
using HomeworkTutor.Infrastructure.Persistence;
using HomeworkTutor.Infrastructure.Queue;
using HomeworkTutor.Infrastructure.Services;
using HomeworkTutor.Infrastructure.Vector;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace HomeworkTutor.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSqlSugar(configuration);

        services.Configure<QdrantOptions>(configuration.GetSection(QdrantOptions.SectionName));
        services.Configure<EmbeddingOptions>(configuration.GetSection(EmbeddingOptions.SectionName));
        services.Configure<VectorIndexOptions>(configuration.GetSection(VectorIndexOptions.SectionName));
        services.Configure<CursorOptions>(configuration.GetSection(CursorOptions.SectionName));
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.Configure<DeepSeekOptions>(configuration.GetSection(DeepSeekOptions.SectionName));
        services.Configure<LlmSettingsOptions>(configuration.GetSection(LlmSettingsOptions.SectionName));
        services.Configure<SpeechToTextOptions>(configuration.GetSection(SpeechToTextOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<AuthOptions>(configuration.GetSection(AuthOptions.SectionName));
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.Configure<WeChatMiniProgramOptions>(configuration.GetSection(WeChatMiniProgramOptions.SectionName));
        services.Configure<WeChatOfficialAccountOptions>(configuration.GetSection(WeChatOfficialAccountOptions.SectionName));
        services.Configure<RedisOptions>(configuration.GetSection(RedisOptions.SectionName));
        services.Configure<AnalysisThrottleOptions>(configuration.GetSection(AnalysisThrottleOptions.SectionName));
        services.Configure<AnalysisQueueOptions>(configuration.GetSection(AnalysisQueueOptions.SectionName));

        var redisCs = configuration.GetSection(RedisOptions.SectionName)["ConnectionString"] ?? "";
        if (!string.IsNullOrWhiteSpace(redisCs))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisCs));
            services.AddSingleton<IAnalysisAdmissionService, RedisAnalysisAdmissionService>();
            services.AddSingleton<IAnalysisQueuePublisher, RedisAnalysisQueuePublisher>();
            services.AddScoped<IAnalysisQueueConsumer, RedisAnalysisQueueConsumer>();
            services.AddHostedService<AnalysisQueueRequeueHostedService>();
        }
        else
        {
            services.AddScoped<IAnalysisAdmissionService, SqlAnalysisAdmissionService>();
            services.AddSingleton<IAnalysisQueuePublisher, NoOpAnalysisQueuePublisher>();
            services.AddScoped<IAnalysisQueueConsumer, DbAnalysisQueueConsumer>();
        }

        services.AddHttpClient();
        services.AddHttpClient<IEmbeddingService, HttpEmbeddingService>(client =>
        {
            // Ollama 冷启动 / 大批量 embedding 可能较慢
            client.Timeout = TimeSpan.FromMinutes(2);
        });
        services.AddHttpClient<ISpeechToTextService, SpeechToTextService>();
        services.AddSingleton<ISecretProtector, AesSecretProtector>();
        services.AddScoped<ILlmUsageLogger, LlmUsageLogger>();
        services.AddScoped<IPersonalLlmGateway, PersonalLlmGateway>();
        services.AddScoped<IUserLlmSettingsService, UserLlmSettingsService>();
        services.AddHttpClient<IOpenAiCompatibleChatClient, OpenAiCompatibleChatClient>((sp, client) =>
        {
            var seconds = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LlmSettingsOptions>>().Value.ChatTimeoutSeconds;
            // 作业识图分析可能长达数分钟；HttpClient 超时需不低于单次 CancelAfter 上限
            client.Timeout = TimeSpan.FromSeconds(Math.Max(Math.Clamp(seconds, 15, 600) + 30, 630));
        });

        services.AddHttpClient<ITutorLlmService, TutorLlmService>((sp, client) =>
        {
            var opt = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CursorOptions>>().Value;
            var seconds = opt.TutorTimeoutSeconds > 0 ? opt.TutorTimeoutSeconds : opt.TimeoutSeconds;
            client.Timeout = TimeSpan.FromSeconds(seconds + 60);
        });

        services.AddHttpClient<CursorCloudAnalysisService>((sp, client) =>
        {
            var timeoutSeconds = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CursorOptions>>().Value.TimeoutSeconds;
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds + 60);
        });

        services.AddScoped<MockHomeworkAnalysisService>();
        services.AddScoped<ILocalHomeworkImageStore, LocalHomeworkImageStore>();
        services.AddScoped<IQuestionDiagramCropService, QuestionDiagramCropService>();
        services.AddScoped<IHomeworkUploadService, HomeworkUploadService>();
        services.AddScoped<IAnalysisQuotaService, AnalysisQuotaService>();
        services.AddScoped<IHomeworkAnalysisService, HomeworkAnalysisOrchestrator>();

        services.AddSingleton<IVectorStoreService, QdrantVectorStoreService>();
        services.AddScoped<IVectorDocumentBuilder, VectorDocumentBuilder>();
        services.AddScoped<IPublicQuestionIndexService, PublicQuestionIndexService>();
        services.AddScoped<IRagRetrievalService, RagRetrievalService>();
        services.AddScoped<IQuestionEmbeddingIndexer, QuestionEmbeddingIndexer>();
        services.AddScoped<IQuestionSimilaritySearch, QuestionSimilaritySearch>();

        services.AddScoped<IHomeworkService, HomeworkService>();
        services.AddScoped<IWrongQuestionService, WrongQuestionService>();
        services.AddScoped<IQuestionService, QuestionService>();
        services.AddScoped<IStudentService, StudentService>();
        services.AddScoped<IReportService, ReportService>();

        services.AddHttpClient<IWrongVariantTrainingGenerator, HomeworkTutor.Infrastructure.Training.WrongVariantTrainingGenerator>((sp, client) =>
        {
            var timeoutSeconds = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CursorOptions>>().Value.TimeoutSeconds;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(120, timeoutSeconds + 60));
        });
        services.AddSingleton<HomeworkTutor.Infrastructure.Training.LocalNumberMorphVariantGenerator>();
        services.AddScoped<IErrorTypedQuestionRetrieval, HomeworkTutor.Infrastructure.Training.VectorErrorTypedQuestionRetrieval>();
        services.AddScoped<ITrainingVariantPrepService, HomeworkTutor.Infrastructure.Training.TrainingVariantPrepService>();
        services.AddHttpClient<HomeworkTutor.Infrastructure.Training.ITrainingPhotoAnswerJudge,
            HomeworkTutor.Infrastructure.Training.TrainingPhotoAnswerJudge>((sp, client) =>
        {
            var timeoutSeconds = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CursorOptions>>().Value.TutorTimeoutSeconds;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(120, timeoutSeconds + 60));
        });
        services.AddScoped<ITrainingPlanService, TrainingPlanService>();
        services.AddScoped<IChatService, ChatService>();
        services.AddSingleton<ICaptchaStore, CaptchaStore>();
        services.AddSingleton<ISmsCodeStore, SmsCodeStore>();
        services.AddSingleton<IEmailCodeStore, EmailCodeStore>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IOfficialAccountService, OfficialAccountService>();

        return services;
    }
}
