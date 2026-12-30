using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HomeworkTutor.Application.Vector;
using HomeworkTutor.Domain;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Vector;

/// <summary>
/// 每日同步：把已发布的公共题写入 SQL Server <c>QuestionEmbeddings</c>（不再写 Qdrant）。
/// </summary>
public class PublicQuestionIndexService(
    ISqlSugarClient db,
    IVectorDocumentBuilder documentBuilder,
    IEmbeddingService embeddingService,
    IOptions<VectorIndexOptions> indexOptions,
    ILogger<PublicQuestionIndexService> logger) : IPublicQuestionIndexService
{
    private const byte SourceTypePublicQuestion = 3;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<VectorIndexResult> RunDailySyncAsync(CancellationToken ct = default)
    {
        var job = new VectorIndexJob
        {
            JobType = "daily_sync_sql",
            StartedAt = AppClock.ChinaNow,
        };
        await db.Insertable(job).ExecuteCommandAsync(ct);

        var success = 0;
        var failed = 0;
        var skipped = 0;

        try
        {
            var batchSize = indexOptions.Value.BatchSize;
            var pending = await db.Queryable<PublicQuestion>()
                .Where(p => p.PublishStatus == 1 &&
                            (p.IndexedAt == null || p.UpdatedAt > p.IndexedAt))
                .OrderBy(p => p.Id)
                .Take(batchSize)
                .ToListAsync(ct);

            job.TotalCount = pending.Count;
            logger.LogInformation(
                "开始同步公共题向量到 SQL QuestionEmbeddings，待处理 {Count} 条",
                pending.Count);

            foreach (var question in pending)
            {
                try
                {
                    var errorStats = await db.Queryable<PublicQuestionErrorStat>()
                        .Where(x => x.PublicQuestionId == question.Id)
                        .Select(x => new ValueTuple<byte, int>(x.ErrorType, x.OccurrenceCount))
                        .ToListAsync(ct);

                    var source = new PublicQuestionSource(
                        question.Id,
                        question.Subject,
                        question.Grade,
                        question.QuestionType,
                        question.Stem,
                        question.StandardAnswer,
                        question.AnswerKeyPoints,
                        question.Difficulty,
                        question.WrongRate,
                        [],
                        errorStats);

                    var drafts = documentBuilder.Build(source);
                    var embeddings = await embeddingService.EmbedBatchAsync(
                        drafts.Select(d => d.ContentText).ToList(), ct);

                    var embeddingIds = new List<long>();
                    var now = AppClock.ChinaNow;

                    for (var i = 0; i < drafts.Count; i++)
                    {
                        var draft = drafts[i];
                        var hash = Sha256(draft.ContentText);
                        var content = draft.ContentText.Length > 3900
                            ? draft.ContentText[..3900]
                            : draft.ContentText;
                        var payloadJson = JsonSerializer.Serialize(new
                        {
                            publicQuestionId = draft.PublicQuestionId,
                            docType = (byte)draft.DocType,
                            docTypeName = draft.DocType.ToString(),
                            subject = draft.Payload.Subject,
                            grade = draft.Payload.Grade,
                            questionType = draft.Payload.QuestionType,
                            difficulty = draft.Payload.Difficulty,
                            wrongRate = draft.Payload.WrongRate,
                            stemPreview = draft.Payload.StemPreview,
                        }, JsonOpts);

                        var byHash = await db.Queryable<QuestionEmbedding>()
                            .Where(x => x.ContentHash == hash)
                            .Take(1)
                            .ToListAsync(ct);
                        if (byHash.Count > 0)
                        {
                            embeddingIds.Add(byHash[0].Id);
                            skipped++;
                            continue;
                        }

                        var existingForSource = await db.Queryable<QuestionEmbedding>()
                            .Where(x => x.SourceType == SourceTypePublicQuestion &&
                                        x.SourceId == question.Id)
                            .ToListAsync(ct);
                        var match = existingForSource.FirstOrDefault(x =>
                            PayloadDocType(x.PayloadJson) == (byte)draft.DocType);

                        if (match is not null)
                        {
                            match.ContentText = content;
                            match.ContentHash = hash;
                            match.EmbeddingJson = JsonSerializer.Serialize(embeddings[i]);
                            match.PayloadJson = payloadJson;
                            match.Grade = question.Grade;
                            match.QuestionType = question.QuestionType;
                            match.Subject = question.Subject;
                            match.UpdatedAt = now;
                            await db.Updateable(match)
                                .UpdateColumns(x => new
                                {
                                    x.ContentText,
                                    x.ContentHash,
                                    x.EmbeddingJson,
                                    x.PayloadJson,
                                    x.Grade,
                                    x.QuestionType,
                                    x.Subject,
                                    x.UpdatedAt,
                                })
                                .ExecuteCommandAsync(ct);
                            embeddingIds.Add(match.Id);
                        }
                        else
                        {
                            var row = new QuestionEmbedding
                            {
                                SourceType = SourceTypePublicQuestion,
                                SourceId = question.Id,
                                Grade = question.Grade,
                                QuestionType = question.QuestionType,
                                Subject = question.Subject,
                                ContentText = content,
                                ContentHash = hash,
                                EmbeddingJson = JsonSerializer.Serialize(embeddings[i]),
                                PayloadJson = payloadJson,
                                CreatedAt = now,
                                UpdatedAt = now,
                            };
                            var newId = await db.Insertable(row).ExecuteReturnBigIdentityAsync(ct);
                            embeddingIds.Add(newId);
                        }
                    }

                    question.IndexedAt = now;
                    // 字段名历史遗留：现为 SQL Embedding 行 Id 列表
                    question.QdrantPointIds = string.Join(",", embeddingIds);
                    question.UpdatedAt = now;
                    await db.Updateable(question)
                        .UpdateColumns(x => new { x.IndexedAt, x.QdrantPointIds, x.UpdatedAt })
                        .ExecuteCommandAsync(ct);

                    success++;
                }
                catch (Exception ex)
                {
                    failed++;
                    logger.LogError(ex, "索引公共题到 SQL 失败 PublicQuestionId={PublicQuestionId}", question.Id);
                }
            }

            job.SuccessCount = success;
            job.FailCount = failed;
            job.SkippedCount = skipped;
            job.CompletedAt = AppClock.ChinaNow;
            await db.Updateable(job).ExecuteCommandAsync(ct);

            logger.LogInformation(
                "SQL 向量同步完成: total={Total}, success={Success}, failed={Failed}, skipped={Skipped}",
                pending.Count, success, failed, skipped);

            return new VectorIndexResult(pending.Count, success, failed, skipped);
        }
        catch (Exception ex)
        {
            job.ErrorMessage = ex.Message;
            job.CompletedAt = AppClock.ChinaNow;
            job.FailCount = failed + 1;
            await db.Updateable(job).ExecuteCommandAsync(ct);
            throw;
        }
    }

    private static byte? PayloadDocType(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            if (doc.RootElement.TryGetProperty("docType", out var el) &&
                el.TryGetByte(out var b))
                return b;
        }
        catch
        {
            /* ignore */
        }

        return null;
    }

    private static string Sha256(string text)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
