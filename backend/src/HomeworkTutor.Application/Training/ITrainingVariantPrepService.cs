using HomeworkTutor.Domain.Entities;

namespace HomeworkTutor.Application.Training;

public record VariantPrepStatusDto(
    long HomeworkId,
    string Status,
    byte Progress,
    string? Stage,
    int NeededCount,
    int ReadyCount,
    string? ErrorMessage,
    bool Ready);

public interface ITrainingVariantPrepService
{
    /// <summary>分析完成后入队/执行预生成（幂等）。</summary>
    Task EnsureQueuedOrRunAsync(long homeworkId, long studentId, CancellationToken ct);

    /// <summary>查询预生成进度。</summary>
    Task<VariantPrepStatusDto> GetStatusAsync(long homeworkId, long studentId, CancellationToken ct);

    /// <summary>Worker/同步执行预生成主体。</summary>
    Task RunAsync(long homeworkId, long studentId, CancellationToken ct);

    /// <summary>
    /// 从指纹缓存/已预生成题库取题；缺口返回种子供同步补生成。
    /// </summary>
    Task<(List<QuestionBankItem> Picked, List<WrongSeedDto> Missing)> TakePreparedAsync(
        IReadOnlyList<WrongSeedDto> seeds,
        byte grade,
        string subject,
        CancellationToken ct);
}
