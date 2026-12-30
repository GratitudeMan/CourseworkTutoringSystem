using HomeworkTutor.Application.Llm;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Logging;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Llm;

public sealed class LlmUsageLogger(
    ISqlSugarClient db,
    ILogger<LlmUsageLogger> logger) : ILlmUsageLogger
{
    public async Task LogAsync(LlmUsageEvent e, CancellationToken ct = default)
    {
        try
        {
            await db.Insertable(new LlmUsageLog
            {
                UserId = e.UserId,
                StudentId = e.StudentId,
                Feature = Truncate(e.Feature, 64) ?? "unknown",
                Provider = Truncate(e.Provider, 32) ?? "unknown",
                Model = Truncate(e.Model, 128),
                PromptTokens = e.PromptTokens,
                CompletionTokens = e.CompletionTokens,
                TotalTokens = e.TotalTokens,
                LatencyMs = e.LatencyMs,
                Success = e.Success,
                ErrorMessage = Truncate(e.ErrorMessage, 500),
                RefType = Truncate(e.RefType, 32),
                RefId = e.RefId,
                ExternalId = Truncate(e.ExternalId, 128),
                VectorSimplified = e.VectorSimplified,
                PromptText = e.VectorSimplified ? CapPrompt(e.PromptText) : null,
                CreatedAt = AppClock.ChinaNow
            }).ExecuteCommandAsync(ct);
        }
        catch (Exception ex)
        {
            // Metering must never break business calls.
            logger.LogWarning(ex,
                "Failed to persist LLM usage log feature={Feature} provider={Provider}",
                e.Feature, e.Provider);
        }
    }

    private static string? Truncate(string? s, int max)
    {
        if (string.IsNullOrEmpty(s)) return s;
        s = s.Trim();
        return s.Length <= max ? s : s[..max];
    }

    /// <summary>提示词可很长，仍设上限避免异常膨胀。</summary>
    private static string? CapPrompt(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        const int max = 200_000;
        return s.Length <= max ? s : s[..max] + "\n…[truncated]";
    }
}
