namespace HomeworkTutor.Application.Homework;

public record AnalysisQuotaDto(
    int Limit,
    int Used,
    int Remaining,
    string UsageDate,
    /// <summary>已启用个人大模型时为 true：不限次，且作业分析不走 Cursor。</summary>
    bool Unlimited = false,
    /// <summary>true = 个人模型；false = 平台 Cursor（受每日次数限制）。</summary>
    bool PersonalLlmEnabled = false);

public interface IAnalysisQuotaService
{
    Task<AnalysisQuotaDto> GetAsync(long studentId, CancellationToken ct);

    /// <summary>
    /// Soft check before pick/upload: remaining must be &gt; 0 (skipped when unlimited).
    /// <paramref name="additionalFiles"/> kept for compatibility (ignored for slot math).
    /// </summary>
    Task EnsureCanUploadAsync(long studentId, int additionalFiles, CancellationToken ct);

    /// <summary>
    /// Atomically consume one daily analysis slot (call when creating a homework analysis).
    /// No-op when personal LLM is enabled (unlimited). Throws if the daily limit is reached.
    /// </summary>
    Task ReserveAsync(long studentId, CancellationToken ct);

    /// <summary>
    /// Return one slot only when analysis fails. Never call on homework delete (prevents gaming).
    /// No-op when personal LLM path did not reserve.
    /// </summary>
    Task ReleaseAsync(long studentId, CancellationToken ct);

    /// <summary>Deprecated no-op; slots are reserved at homework create.</summary>
    Task RecordUploadsAsync(long studentId, int fileCount, CancellationToken ct);

    /// <summary>入队前判定分析引擎（已启用个人模型 → Personal，否则 Cursor）。</summary>
    Task<AnalysisEngine> ResolveEngineAsync(long studentId, CancellationToken ct);
}
