namespace HomeworkTutor.Application.Vector;

public enum VectorDocType : byte
{
    Question = 1,
    Solution = 2,
    Diagnosis = 3
}

public record VectorDocumentPayload(
    long PublicQuestionId,
    VectorDocType DocType,
    string Subject,
    byte Grade,
    byte QuestionType,
    byte Difficulty,
    string[] KnowledgePoints,
    decimal? WrongRate,
    string StemPreview);

public record VectorDocumentDraft(
    long PublicQuestionId,
    VectorDocType DocType,
    string ContentText,
    VectorDocumentPayload Payload);

public record RagQuery(
    string QueryText,
    VectorDocType? DocType = null,
    byte? Grade = null,
    string? Subject = null,
    int TopK = 5);

public record RagHit(
    long PublicQuestionId,
    VectorDocType DocType,
    float Score,
    string ContentText,
    VectorDocumentPayload Payload);

public interface IEmbeddingService
{
    int Dimensions { get; }
    Task<float[]> EmbedAsync(string text, CancellationToken ct = default);
    Task<IReadOnlyList<float[]>> EmbedBatchAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}

public interface IVectorStoreService
{
    Task EnsureCollectionAsync(CancellationToken ct = default);
    Task UpsertAsync(long pointId, float[] vector, VectorDocumentPayload payload, CancellationToken ct = default);
    Task<IReadOnlyList<(long PointId, float Score, VectorDocumentPayload Payload)>> SearchAsync(
        float[] queryVector,
        int topK,
        VectorDocType? docType = null,
        byte? grade = null,
        CancellationToken ct = default);
}

public interface IVectorDocumentBuilder
{
    IReadOnlyList<VectorDocumentDraft> Build(PublicQuestionSource source);
}

public interface IPublicQuestionIndexService
{
    Task<VectorIndexResult> RunDailySyncAsync(CancellationToken ct = default);
}

public interface IRagRetrievalService
{
    Task<IReadOnlyList<RagHit>> SearchAsync(RagQuery query, CancellationToken ct = default);
}

public record PublicQuestionSource(
    long Id,
    string Subject,
    byte Grade,
    byte QuestionType,
    string Stem,
    string? StandardAnswer,
    string? AnswerKeyPoints,
    byte Difficulty,
    decimal? WrongRate,
    IReadOnlyList<string> KnowledgePoints,
    IReadOnlyList<(byte ErrorType, int Count)> ErrorStats);

public record VectorIndexResult(int Total, int Success, int Failed, int Skipped);
