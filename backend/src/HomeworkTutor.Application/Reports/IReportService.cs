namespace HomeworkTutor.Application.Reports;

public record DashboardStudentDto(string NickName, byte Grade, byte Semester = 1);

public record WeakPointDto(string Name, int MasteryPercent, string Level);

public record TrendPointDto(string DateLabel, string Date, int AccuracyPercent, int HomeworkCount);

public record ErrorTypeShareDto(string Name, int Count, int Percent);

public record DashboardActivityDto(
    string Type,
    string Title,
    string Meta,
    DateTime At,
    long? RefId = null,
    int? TotalQuestions = null,
    int? CorrectCount = null,
    int? WrongCount = null,
    int? AccuracyPercent = null,
    IReadOnlyList<string>? Highlights = null,
    string? Subject = null);

public record DashboardWeekDto(
    string WeekLabel,
    DateTime WeekStart,
    DateTime WeekEnd,
    int HomeworkCount,
    int WrongCount,
    int TrainingCompleted,
    int TrainingStarted,
    decimal TrainingCompletionRate,
    int AccuracyPercent,
    int TotalQuestions,
    int CorrectCount,
    string? Subject,
    IReadOnlyList<string> WeakPoints,
    IReadOnlyList<WeakPointDto> WeakPointDetails,
    IReadOnlyList<TrendPointDto> AccuracyTrend,
    IReadOnlyList<ErrorTypeShareDto> ErrorTypeShares,
    string Summary,
    IReadOnlyList<DashboardActivityDto> RecentActivities);

public record DashboardResponse(
    DashboardStudentDto Student,
    DashboardWeekDto ThisWeek);

public record ActivityListResponse(
    IReadOnlyList<DashboardActivityDto> Items,
    int Page,
    int PageSize,
    int Total);

public interface IReportService
{
    /// <param name="subject">空/全部 = 不限学科；数学/语文/英语/物理/化学 = 按学科切片。</param>
    Task<DashboardResponse?> GetDashboardAsync(long studentId, string? subject, CancellationToken ct);

    /// <summary>全部学情动态（作业分析结果 + 训练动态），按时间倒序分页。</summary>
    Task<ActivityListResponse> ListActivitiesAsync(
        long studentId,
        int page,
        int pageSize,
        CancellationToken ct);
}
