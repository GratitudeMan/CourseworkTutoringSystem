namespace HomeworkTutor.Application.Homework;

public record WrongQuestionListItemDto(
    long Id,
    long QuestionId,
    long HomeworkId,
    string? HomeworkTitle,
    string Subject,
    int QuestionNo,
    byte QuestionType,
    string QuestionTypeName,
    string Stem,
    byte? ErrorType,
    string? ErrorTypeName,
    string? DiagnosisSummary,
    byte ReviewStatus,
    string ReviewStatusName,
    DateTime? NextReviewAt,
    DateTime CreatedAt);

public record WrongQuestionListResponse(
    IReadOnlyList<WrongQuestionListItemDto> Items,
    int Page,
    int PageSize,
    int Total);

public record WrongQuestionHomeworkBriefDto(
    long Id,
    string? Title,
    string Subject,
    DateTime SubmittedAt);

public record WrongQuestionDetailResponse(
    long Id,
    byte ReviewStatus,
    string ReviewStatusName,
    DateTime? NextReviewAt,
    DateTime CreatedAt,
    WrongQuestionHomeworkBriefDto Homework,
    QuestionResultDto Question);

public record UpdateWrongQuestionReviewRequest(byte ReviewStatus);

public record UpdateWrongQuestionReviewResponse(
    long Id,
    byte ReviewStatus,
    string ReviewStatusName,
    DateTime? NextReviewAt);

public interface IWrongQuestionService
{
    Task<WrongQuestionListResponse> ListAsync(
        long studentId,
        int page,
        int pageSize,
        byte? reviewStatus,
        string? subject,
        byte? questionType,
        CancellationToken ct);

    Task<WrongQuestionDetailResponse?> GetDetailAsync(long id, long studentId, CancellationToken ct);

    Task<UpdateWrongQuestionReviewResponse?> UpdateReviewAsync(
        long id,
        long studentId,
        UpdateWrongQuestionReviewRequest request,
        CancellationToken ct);
}
