using System.Security.Cryptography;
using System.Text.Json;
using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Vector;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Infrastructure.Analysis;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Vector;

public sealed class QuestionSimilaritySearch(
    ISqlSugarClient db,
    IEmbeddingService embedding,
    ILocalHomeworkImageStore imageStore,
    ILogger<QuestionSimilaritySearch> logger) : IQuestionSimilaritySearch
{
    private const int SubjectCandidateLimit = 800;

    public async Task<IReadOnlyList<QuestionSimilarityHit>> SearchAsync(
        string text,
        byte? grade,
        byte? questionType,
        string? subject,
        int topK,
        CancellationToken ct)
    {
        return await SearchInternalAsync(
            text, grade, questionType, subject, topK,
            candidateLimit: 200,
            excludeSourceIds: null,
            ct);
    }

    public async Task<IReadOnlyList<QuestionSimilarityHit>> SearchForHomeworkAnalysisAsync(
        long excludeHomeworkId,
        string? title,
        byte grade,
        string subject,
        string? queryHint,
        IReadOnlyList<string>? imageContentHashes,
        int topK,
        CancellationToken ct)
    {
        topK = Math.Clamp(topK, 1, 20);
        var subjectNorm = Subjects.Normalize(subject);
        var excludeIds = await LoadExcludeQuestionIdsAsync(excludeHomeworkId, ct);
        var merged = new Dictionary<long, QuestionSimilarityHit>();

        // 1) 同学科：当前卷面文件哈希命中历史作业 → 高相似（解决纯图片重传）
        if (imageContentHashes is { Count: > 0 })
        {
            var byHash = await FindHitsByImageHashesAsync(
                excludeHomeworkId, subjectNorm, imageContentHashes, topK, ct);
            foreach (var h in byHash)
                merged[h.SourceId] = h;

            if (byHash.Count > 0 && string.IsNullOrWhiteSpace(queryHint))
            {
                queryHint = string.Join(
                    "\n",
                    byHash.Select(h => h.ContentText.Length > 160 ? h.ContentText[..160] : h.ContentText)
                        .Take(3));
            }
        }

        // 2) 同学科向量检索（不限学生）
        var queryText = BuildAnalysisQuery(title, subjectNorm, grade, queryHint);
        if (!string.IsNullOrWhiteSpace(queryText))
        {
            var hits = await SearchInternalAsync(
                queryText, grade, null, subjectNorm, topK,
                SubjectCandidateLimit, excludeIds, ct);

            if (hits.Count < topK)
            {
                var wider = await SearchInternalAsync(
                    queryText, null, null, subjectNorm, topK,
                    SubjectCandidateLimit, excludeIds, ct);
                hits = MergeHits(hits, wider, topK);
            }

            foreach (var h in hits)
            {
                if (merged.TryGetValue(h.SourceId, out var old))
                {
                    if (h.Score > old.Score) merged[h.SourceId] = h;
                }
                else merged[h.SourceId] = h;
            }
        }

        var list = merged.Values.OrderByDescending(x => x.Score).Take(topK).ToList();
        if (list.Count > 0)
        {
            logger.LogInformation(
                "作业相似检索(同学科) homeworkId={HomeworkId} subject={Subject} hashHits={Hash} hits={Hits} topScore={Top:F3}",
                excludeHomeworkId, subjectNorm,
                imageContentHashes?.Count ?? 0,
                list.Count, list[0].Score);
        }
        else
        {
            logger.LogInformation(
                "作业相似检索无命中(同学科) homeworkId={HomeworkId} subject={Subject}",
                excludeHomeworkId, subjectNorm);
        }

        return list;
    }

    private async Task<IReadOnlyList<QuestionSimilarityHit>> FindHitsByImageHashesAsync(
        long excludeHomeworkId,
        string subjectNorm,
        IReadOnlyList<string> imageContentHashes,
        int topK,
        CancellationToken ct)
    {
        var want = imageContentHashes
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .Select(h => h.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        if (want.Count == 0) return Array.Empty<QuestionSimilarityHit>();

        var candidates = await db.Queryable<HomeworkImage, Homework>(
                (img, h) => new JoinQueryInfos(JoinType.Inner, img.HomeworkId == h.Id))
            .Where((img, h) => h.Status == 2
                               && h.Id != excludeHomeworkId
                               && h.Subject == subjectNorm)
            .OrderBy((img, h) => h.CompletedAt ?? h.SubmittedAt, OrderByType.Desc)
            .Take(160)
            .Select((img, h) => new { img.OssKey, HomeworkId = h.Id })
            .ToListAsync(ct);

        var matchedHw = new HashSet<long>();
        foreach (var c in candidates)
        {
            if (matchedHw.Count >= 3) break;
            var path = imageStore.ResolveFullPath(c.OssKey);
            if (path is null || !File.Exists(path)) continue;
            var hash = await Sha256FileAsync(path, ct);
            if (want.Contains(hash))
                matchedHw.Add(c.HomeworkId);
        }

        if (matchedHw.Count == 0) return Array.Empty<QuestionSimilarityHit>();

        var qIds = await db.Queryable<Question>()
            .Where(q => matchedHw.Contains(q.HomeworkId))
            .Select(q => q.Id)
            .ToListAsync(ct);
        if (qIds.Count == 0) return Array.Empty<QuestionSimilarityHit>();

        var embs = await db.Queryable<QuestionEmbedding>()
            .Where(e => e.SourceType == 1 && qIds.Contains(e.SourceId))
            .OrderBy(e => e.Id, OrderByType.Desc)
            .Take(topK)
            .ToListAsync(ct);

        logger.LogInformation(
            "同学科卷面哈希命中 homeworkId={HomeworkId} matchedHomeworks={Hw} embeddings={Emb}",
            excludeHomeworkId, matchedHw.Count, embs.Count);

        return embs.Select(e => new QuestionSimilarityHit(
            e.Id, e.SourceType, e.SourceId, 0.97f, e.ContentText, e.PayloadJson)).ToList();
    }

    private async Task<IReadOnlyList<QuestionSimilarityHit>> SearchInternalAsync(
        string text,
        byte? grade,
        byte? questionType,
        string? subject,
        int topK,
        int candidateLimit,
        HashSet<long>? excludeSourceIds,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<QuestionSimilarityHit>();
        topK = Math.Clamp(topK, 1, 20);
        candidateLimit = Math.Clamp(candidateLimit, 50, 2000);

        float[] query;
        try
        {
            query = await embedding.EmbedAsync(text.Trim(), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "相似度检索 embedding 失败");
            return Array.Empty<QuestionSimilarityHit>();
        }

        var q = db.Queryable<QuestionEmbedding>();
        if (grade is > 0) q = q.Where(x => x.Grade == grade.Value);
        if (questionType is > 0) q = q.Where(x => x.QuestionType == questionType.Value);
        if (!string.IsNullOrWhiteSpace(subject))
            q = q.Where(x => x.Subject == subject);

        var candidates = await q.OrderBy(x => x.Id, OrderByType.Desc).Take(candidateLimit).ToListAsync(ct);
        var scored = new List<QuestionSimilarityHit>();
        foreach (var c in candidates)
        {
            if (excludeSourceIds is { Count: > 0 } && excludeSourceIds.Contains(c.SourceId))
                continue;

            float[]? vec;
            try
            {
                vec = JsonSerializer.Deserialize<float[]>(c.EmbeddingJson);
            }
            catch
            {
                continue;
            }
            if (vec is null || vec.Length == 0) continue;
            var score = Cosine(query, vec);
            scored.Add(new QuestionSimilarityHit(
                c.Id, c.SourceType, c.SourceId, score, c.ContentText, c.PayloadJson));
        }

        return scored.OrderByDescending(x => x.Score).Take(topK).ToList();
    }

    private async Task<HashSet<long>> LoadExcludeQuestionIdsAsync(long excludeHomeworkId, CancellationToken ct)
    {
        if (excludeHomeworkId <= 0) return [];
        var ids = await db.Queryable<Question>()
            .Where(q => q.HomeworkId == excludeHomeworkId)
            .Select(q => q.Id)
            .ToListAsync(ct);
        return ids.Count == 0 ? [] : ids.ToHashSet();
    }

    private static IReadOnlyList<QuestionSimilarityHit> MergeHits(
        IReadOnlyList<QuestionSimilarityHit> a,
        IReadOnlyList<QuestionSimilarityHit> b,
        int topK)
    {
        var merged = a.ToDictionary(h => h.SourceId);
        foreach (var h in b)
        {
            if (!merged.ContainsKey(h.SourceId))
                merged[h.SourceId] = h;
            else if (h.Score > merged[h.SourceId].Score)
                merged[h.SourceId] = h;
        }
        return merged.Values.OrderByDescending(x => x.Score).Take(topK).ToList();
    }

    private static string BuildAnalysisQuery(string? title, string subject, byte grade, string? queryHint)
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(queryHint))
        {
            var hint = queryHint.Trim();
            if (hint.Length > 800) hint = hint[..800];
            parts.Add(hint);
        }

        var titleKey = (title ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(titleKey) && !IsGenericTitle(titleKey))
            parts.Add(titleKey);

        if (parts.Count == 0)
            parts.Add($"{subject} 年级{grade} 作业题");

        return string.Join("\n", parts);
    }

    private static bool IsGenericTitle(string title)
    {
        var t = title.Trim();
        return t is "家庭作业" or "作业" or "练习" or "练习题" or "homework" or "Homework";
    }

    internal static async Task<string> Sha256FileAsync(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static float Cosine(float[] a, float[] b)
    {
        var n = Math.Min(a.Length, b.Length);
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < n; i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }
        if (na <= 1e-12 || nb <= 1e-12) return 0;
        return (float)(dot / (Math.Sqrt(na) * Math.Sqrt(nb)));
    }
}

