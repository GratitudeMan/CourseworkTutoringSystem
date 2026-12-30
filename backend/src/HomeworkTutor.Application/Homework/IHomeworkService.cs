namespace HomeworkTutor.Application.Homework;

public record CreateHomeworkRequest(byte SourceType, string? Title, List<HomeworkImageDto> Images, string? Subject = null);
public record HomeworkImageDto(string OssKey, int SortOrder);

public record UploadHomeworkImageResponse(
    string OssKey,
    string Url,
    long SizeBytes,
    string ContentType);

public record CreateHomeworkResponse(long HomeworkId, long TaskId, string Status);

public record AnalysisTaskStatusResponse(
    long TaskId,
    string Status,
    byte Progress,
    string? Stage,
    long HomeworkId,
    string? ErrorMessage = null);

public record DiagnosisDto(
    byte ErrorType,
    string ErrorTypeName,
    string Summary,
    decimal? Confidence,
    QuestionSolutionDto? Solution);

public record QuestionResultDto(
    long Id,
    int QuestionNo,
    byte QuestionType,
    string Stem,
    string? StudentAnswer,
    string? StandardAnswer,
    bool? IsCorrect,
    byte JudgeMode,
    DiagnosisDto? Diagnosis,
    QuestionSolutionDto? Solution,
    bool ManualConfirmed = false,
    string? CropImageUrl = null);

public record HomeworkListItemDto(
    long Id,
    string? Title,
    string Subject,
    byte SourceType,
    string Status,
    int TotalQuestions,
    int CorrectCount,
    int WrongCount,
    DateTime SubmittedAt,
    DateTime? CompletedAt,
    string? Stage = null,
    byte Progress = 0,
    string? ErrorMessage = null,
    long? TaskId = null);

public record HomeworkListResponse(
    IReadOnlyList<HomeworkListItemDto> Items,
    int Page,
    int PageSize,
    int Total);

public record HomeworkDetailResponse(
    long Id,
    string? Title,
    string Subject,
    byte SourceType,
    string Status,
    int TotalQuestions,
    int CorrectCount,
    int WrongCount,
    DateTime SubmittedAt,
    DateTime? CompletedAt,
    List<HomeworkImageDto> Images,
    List<QuestionResultDto> Questions,
    string? ErrorMessage = null,
    string? Stage = null,
    long? TaskId = null);

public interface IHomeworkService
{
    Task<CreateHomeworkResponse> CreateAsync(long studentId, CreateHomeworkRequest request, CancellationToken ct);
    Task<CreateHomeworkResponse> RetryAsync(long homeworkId, long studentId, CancellationToken ct);
    Task<HomeworkListResponse> ListAsync(long studentId, int page, int pageSize, string? subject, CancellationToken ct);
    Task<AnalysisTaskStatusResponse?> GetTaskStatusAsync(long taskId, CancellationToken ct);
    Task<AnalysisTaskStatusResponse?> GetLatestTaskByHomeworkAsync(long homeworkId, long studentId, CancellationToken ct);
    Task<HomeworkDetailResponse?> GetDetailAsync(long homeworkId, long studentId, CancellationToken ct);
    Task<bool> DeleteAsync(long homeworkId, long studentId, CancellationToken ct);
}
