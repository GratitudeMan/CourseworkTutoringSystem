using HomeworkTutor.Application.Llm;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Llm;

public record PersonalLlmTryResult(
    bool Ok,
    string? Content,
    string Provider,
    string Model,
    string Message,
    int LatencyMs);

/// <summary>
/// Resolve personal LLM credentials and complete chat when user has enabled settings.
/// Returns null when personal LLM is unavailable (caller should fall back to Cursor).
/// </summary>
public interface IPersonalLlmGateway
{
    Task<long?> ResolveUserIdFromStudentAsync(long studentId, CancellationToken ct);

    Task<PersonalLlmTryResult?> TryCompleteAsync(
        long? userId,
        long? studentId,
        string feature,
        string systemPrompt,
        string userPrompt,
        IReadOnlyList<(string MimeType, string Base64Data)>? images,
        bool forceImages,
        double temperature,
        int maxTokens,
        int timeoutSeconds,
        string? refType,
        long? refId,
        CancellationToken ct,
        bool vectorSimplified = false,
        string? promptTextForLog = null);
}

public sealed class PersonalLlmGateway(
    ISqlSugarClient db,
    IUserLlmSettingsService llmSettings,
    IOpenAiCompatibleChatClient chatClient,
    ILogger<PersonalLlmGateway> logger) : IPersonalLlmGateway
{
    public async Task<long?> ResolveUserIdFromStudentAsync(long studentId, CancellationToken ct)
    {
        if (studentId <= 0) return null;
        var rows = await db.Queryable<Student>()
            .Where(s => s.Id == studentId)
            .Select(s => s.UserId)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count == 0 || rows[0] <= 0 ? null : rows[0];
    }

    public async Task<PersonalLlmTryResult?> TryCompleteAsync(
        long? userId,
        long? studentId,
        string feature,
        string systemPrompt,
        string userPrompt,
        IReadOnlyList<(string MimeType, string Base64Data)>? images,
        bool forceImages,
        double temperature,
        int maxTokens,
        int timeoutSeconds,
        string? refType,
        long? refId,
        CancellationToken ct,
        bool vectorSimplified = false,
        string? promptTextForLog = null)
    {
        var uid = userId;
        if (uid is null or <= 0 && studentId is > 0)
            uid = await ResolveUserIdFromStudentAsync(studentId.Value, ct);
        if (uid is null or <= 0)
            return null;

        var creds = await llmSettings.ResolveEnabledAsync(uid.Value, ct);
        if (creds is null)
        {
            logger.LogInformation(
                "No enabled personal LLM for userId={UserId} feature={Feature}; use platform fallback",
                uid, feature);
            return null;
        }

        var needsVision = images is { Count: > 0 };
        if (needsVision && !forceImages && !LlmProviderCatalog.SupportsVision(creds.Provider))
        {
            logger.LogWarning(
                "Skip personal LLM {Provider}/{Model} for {Feature}: provider has no vision; fall back to platform",
                creds.Provider, creds.Model, feature);
            return null;
        }

        IReadOnlyList<(string MimeType, string Base64Data)>? sendImages = null;
        if (needsVision && (forceImages || LlmProviderCatalog.SupportsVision(creds.Provider)))
            sendImages = images;

        if (needsVision && sendImages is null)
        {
            logger.LogInformation(
                "Skip personal LLM {Provider} for {Feature}: images required but provider has no vision",
                creds.Provider, feature);
            return null;
        }

        logger.LogInformation(
            "Trying personal LLM {Provider}/{Model} for {Feature} userId={UserId} vectorSimplified={VectorSimplified}",
            creds.Provider, creds.Model, feature, uid, vectorSimplified);

        var result = await chatClient.CompleteAsync(new OpenAiChatRequest(
            creds.Provider,
            creds.BaseUrl,
            creds.Model,
            creds.ApiKey,
            userPrompt,
            sendImages,
            new LlmCallContext(
                feature,
                uid,
                studentId,
                refType,
                refId,
                vectorSimplified,
                vectorSimplified ? (promptTextForLog ?? userPrompt) : null),
            systemPrompt,
            temperature,
            maxTokens,
            timeoutSeconds,
            ForceImages: forceImages && sendImages is { Count: > 0 }), ct);

        if (result.Ok && !string.IsNullOrWhiteSpace(result.Content))
        {
            return new PersonalLlmTryResult(true, result.Content, creds.Provider, creds.Model, "ok", result.LatencyMs);
        }

        logger.LogWarning(
            "Personal LLM {Provider} failed for {Feature}: {Msg}; will fall back if available",
            creds.Provider, feature, result.Message);
        return new PersonalLlmTryResult(false, result.Content, creds.Provider, creds.Model, result.Message, result.LatencyMs);
    }
}
