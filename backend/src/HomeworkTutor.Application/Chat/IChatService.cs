namespace HomeworkTutor.Application.Chat;

public record CreateChatSessionRequest(long? QuestionId = null, long? TrainingItemId = null);

public record SendChatMessageRequest(string Content, string? InputType = "text");

public record ChatMessageDto(
    long Id,
    string Role,
    string Content,
    string? InputType,
    DateTime CreatedAt);

public record ChatSessionDto(
    long Id,
    long? QuestionId,
    long? TrainingItemId,
    byte Status,
    string StatusName,
    int RoundCount,
    int MaxRounds,
    int RemainingRounds,
    string QuestionBrief,
    IReadOnlyList<ChatMessageDto> Messages);

public record SendChatMessageResponse(
    long MessageId,
    string Role,
    string Content,
    int RoundCount,
    int RemainingRounds,
    string? UserContent = null,
    string? LlmProvider = null,
    bool UsedFallback = false);

public interface IChatService
{
    Task<ChatSessionDto> CreateSessionAsync(long studentId, CreateChatSessionRequest request, CancellationToken ct);
    Task<ChatSessionDto?> GetSessionAsync(long studentId, long sessionId, CancellationToken ct);
    Task<SendChatMessageResponse?> SendTextAsync(long studentId, long sessionId, SendChatMessageRequest request, CancellationToken ct);
    Task<SendChatMessageResponse?> SendVoiceAsync(
        long studentId,
        long sessionId,
        Stream audio,
        string fileName,
        string contentType,
        string? clientTranscript,
        CancellationToken ct);
    Task<ChatSessionDto?> CloseAsync(long studentId, long sessionId, CancellationToken ct);
}

/// <summary>Resolved reply from user LLM or platform Cursor fallback.</summary>
public record TutorLlmResult(
    string Content,
    string Provider,
    bool UsedFallback);

public interface ITutorLlmService
{
    Task<TutorLlmResult> ReplyAsync(long studentId, TutorContext context, string userMessage, CancellationToken ct);
}

public interface ISpeechToTextService
{
    Task<string?> TranscribeAsync(Stream audio, string fileName, string contentType, CancellationToken ct);
}

public record TutorContext(
    string Stem,
    string? StudentAnswer,
    string? StandardAnswer,
    string? DiagnosisSummary,
    IReadOnlyList<(string Role, string Content)> History,
    IReadOnlyList<string>? HomeworkImageOssKeys = null);
