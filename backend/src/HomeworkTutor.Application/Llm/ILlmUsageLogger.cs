namespace HomeworkTutor.Application.Llm;

public static class LlmUsageFeatures
{
    public const string TutorChat = "tutor_chat";
    public const string HomeworkAnalysis = "homework_analysis";
    public const string VariantGen = "variant_gen";
    public const string PhotoJudge = "photo_judge";
    public const string LlmTest = "llm_test";
    public const string Embedding = "embedding";
}

public static class LlmUsageRefTypes
{
    public const string ChatSession = "ChatSession";
    public const string Homework = "Homework";
    public const string TrainingPlan = "TrainingPlan";
}

/// <summary>Caller context attached to OpenAI-compatible / agent calls for metering.</summary>
public record LlmCallContext(
    string Feature,
    long? UserId = null,
    long? StudentId = null,
    string? RefType = null,
    long? RefId = null,
    /// <summary>本次调用是否注入了向量相似题简化提示。</summary>
    bool VectorSimplified = false,
    /// <summary>向量简化时记录的完整用户提示词（可很长）。</summary>
    string? PromptText = null);

public record LlmUsageEvent(
    string Feature,
    string Provider,
    string? Model = null,
    int? PromptTokens = null,
    int? CompletionTokens = null,
    int? TotalTokens = null,
    int? LatencyMs = null,
    bool Success = false,
    string? ErrorMessage = null,
    long? UserId = null,
    long? StudentId = null,
    string? RefType = null,
    long? RefId = null,
    string? ExternalId = null,
    bool VectorSimplified = false,
    string? PromptText = null);

public interface ILlmUsageLogger
{
    Task LogAsync(LlmUsageEvent e, CancellationToken ct = default);
}
