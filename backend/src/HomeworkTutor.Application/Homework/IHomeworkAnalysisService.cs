namespace HomeworkTutor.Application.Homework;

public record HomeworkImageRef(string OssKey, int SortOrder);

/// <param name="Stage">如 page:2/3 表示多页分析进度。</param>
public record AnalysisProgressReport(string Stage, byte Progress);

public record HomeworkAnalysisContext(
    long HomeworkId,
    string? Title,
    byte Grade,
    string Subject,
    IReadOnlyList<HomeworkImageRef> Images,
    long StudentId = 0,
    long? UserId = null,
    byte Semester = 1,
    AnalysisEngine Engine = AnalysisEngine.Cursor,
    Func<AnalysisProgressReport, CancellationToken, Task>? ReportProgress = null);

/// <summary>示意图在源作业图中的归一化矩形（0–1，相对整图宽高）。</summary>
public record ImageRegionDto(int SourceImageIndex, double X, double Y, double Width, double Height);

public record AnalyzedQuestionDto(
    int QuestionNo,
    byte QuestionType,
    string Stem,
    string StudentAnswer,
    string StandardAnswer,
    bool IsCorrect,
    byte? ErrorType,
    string? DiagnosisSummary,
    IReadOnlyList<SolutionStepDto>? SolutionSteps = null,
    string? SolutionExplanation = null,
    string? SolutionSetup = null,
    string? SolutionFinalFormula = null,
    string? SolutionContentFormat = null,
    decimal JudgeConfidence = 0.9m,
    decimal DiagnosisConfidence = 0.85m,
    string? DiagramDescription = null,
    ImageRegionDto? ImageRegion = null,
    string? CropImageKey = null,
    string? ImageRegionJson = null);

public record HomeworkAnalysisResult(
    IReadOnlyList<AnalyzedQuestionDto> Questions,
    string Provider,
    string? SolutionContentFormat = null);

public interface IHomeworkAnalysisService
{
    Task<HomeworkAnalysisResult> AnalyzeAsync(HomeworkAnalysisContext context, CancellationToken ct);
}
