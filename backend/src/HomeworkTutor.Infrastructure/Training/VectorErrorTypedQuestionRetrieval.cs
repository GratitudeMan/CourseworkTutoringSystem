using System.Text.Json;
using HomeworkTutor.Application.Training;
using HomeworkTutor.Application.Vector;
using Microsoft.Extensions.Logging;

namespace HomeworkTutor.Infrastructure.Training;

/// <summary>用题向量检索历史相似题，映射到 QuestionBank Id（SourceType=2）或跳过。</summary>
public sealed class VectorErrorTypedQuestionRetrieval(
    IQuestionSimilaritySearch similarity,
    ILogger<VectorErrorTypedQuestionRetrieval> logger) : IErrorTypedQuestionRetrieval
{
    public async Task<IReadOnlyList<long>> FindCandidateBankIdsAsync(
        WrongSeedDto seed,
        byte grade,
        string subject,
        int take,
        CancellationToken ct)
    {
        take = Math.Clamp(take, 1, 20);
        var text = $"{seed.Stem} {seed.ErrorTypeName}".Trim();
        var hits = await similarity.SearchAsync(
            text,
            grade,
            seed.QuestionType,
            subject,
            take * 3,
            ct);

        var bankIds = new List<long>();
        foreach (var h in hits.Where(x => x.Score >= 0.75f))
        {
            if (h.SourceType == 2)
            {
                bankIds.Add(h.SourceId);
                continue;
            }

            // HomeworkQuestion：尝试从 Payload 或同题干指纹找题库
            try
            {
                if (!string.IsNullOrWhiteSpace(h.PayloadJson))
                {
                    using var doc = JsonDocument.Parse(h.PayloadJson);
                    if (doc.RootElement.TryGetProperty("bankId", out var bid) && bid.TryGetInt64(out var id))
                        bankIds.Add(id);
                }
            }
            catch
            {
                /* ignore */
            }
        }

        if (bankIds.Count == 0 && hits.Count > 0)
        {
            logger.LogDebug(
                "向量命中 {HitCount} 但无题库 Id，seedQ={QuestionId} topScore={Score:F3}",
                hits.Count,
                seed.QuestionId,
                hits[0].Score);
        }

        return bankIds.Distinct().Take(take).ToList();
    }
}
