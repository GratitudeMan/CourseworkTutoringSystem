namespace HomeworkTutor.Application.Training;

/// <param name="HomeworkId">来源作业</param>
/// <param name="QuestionTypes">
/// null：按错因覆盖，基于错题生成换数字的变式题；
/// 非 null：按所选题型从题库抽题（空数组=全部题型 1-4）。
/// </param>
/// <param name="ForceNew">为 true 时放弃同作业未完成训练包并重新生成</param>
public record GenerateTrainingPlanRequest(
    long HomeworkId,
    IReadOnlyList<byte>? QuestionTypes = null,
    bool ForceNew = false);

/// <summary>unfinished=待做/进行中；finished=已完成（不含已放弃）</summary>
public record TrainingPlanListItemDto(
    long Id,
    long? HomeworkId,
    string Title,
    byte Status,
    string StatusName,
    int QuestionCount,
    int CompletedCount,
    int CorrectCount,
    IReadOnlyList<string> TargetTypes,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public record TrainingPlanListResponse(
    IReadOnlyList<TrainingPlanListItemDto> Items,
    int Page,
    int PageSize,
    int Total);

public record SubmitTrainingAnswerRequest(long ItemId, string Answer);

/// <summary>整卷提交中的单题作答。</summary>
public record BatchTrainingAnswerItem(
    long ItemId,
    string? Answer,
    IReadOnlyList<string>? ImageKeys);

public record BatchSubmitTrainingRequest(IReadOnlyList<BatchTrainingAnswerItem> Answers);

public record TrainingOptionDto(string Key, string Text);

public record TrainingItemDto(
    long ItemId,
    int SortOrder,
    byte QuestionType,
    string QuestionTypeName,
    string Stem,
    IReadOnlyList<TrainingOptionDto>? Options,
    bool? IsCorrect,
    bool Answered,
    /// <summary>仅已作答后返回，便于前端展示讲解。</summary>
    string? StandardAnswer,
    string? Explanation,
    /// <summary>应用题是否需拍照作答（无选项的应用题）。</summary>
    bool RequiresPhoto = false,
    /// <summary>数形结合：复用原错题裁剪示意图 URL。</summary>
    string? CropImageUrl = null);

public record TrainingPlanDto(
    long Id,
    long? HomeworkId,
    string Title,
    byte Status,
    string StatusName,
    int QuestionCount,
    int CompletedCount,
    IReadOnlyList<string> TargetTypes,
    IReadOnlyList<TrainingItemDto> Items,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public record SubmitTrainingAnswerResponse(
    long ItemId,
    bool IsCorrect,
    string? StandardAnswer,
    string? Explanation,
    int CompletedCount,
    int QuestionCount,
    bool PlanFinished);

public interface ITrainingPlanService
{
    Task<TrainingPlanDto> GenerateAsync(long studentId, GenerateTrainingPlanRequest request, CancellationToken ct);
    Task<TrainingPlanDto?> GetCurrentAsync(long studentId, CancellationToken ct);
    Task<TrainingPlanDto?> GetByIdAsync(long studentId, long planId, CancellationToken ct);
    Task<TrainingPlanListResponse> ListAsync(
        long studentId,
        string statusGroup,
        int page,
        int pageSize,
        CancellationToken ct);
    Task<TrainingPlanDto?> AbandonAsync(long studentId, long planId, CancellationToken ct);
    Task<SubmitTrainingAnswerResponse?> SubmitAsync(long studentId, long planId, SubmitTrainingAnswerRequest request, CancellationToken ct);
    /// <summary>整卷提交：选择题/填空文本判分，应用题过程图 AI 判分。</summary>
    Task<TrainingPlanDto?> BatchSubmitAsync(long studentId, long planId, BatchSubmitTrainingRequest request, CancellationToken ct);
    Task<TrainingPlanDto?> CompleteAsync(long studentId, long planId, CancellationToken ct);
}
