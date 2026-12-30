using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HomeworkTutor.Application.Vector;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Logging;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Vector;

public sealed class QuestionEmbeddingIndexer(
    ISqlSugarClient db,
    IEmbeddingService embedding,
    ILogger<QuestionEmbeddingIndexer> logger) : IQuestionEmbeddingIndexer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task IndexHomeworkQuestionsAsync(long homeworkId, CancellationToken ct)
    {
        var homeworks = await db.Queryable<Homework>()
            .Where(h => h.Id == homeworkId)
            .Take(1)
            .ToListAsync(ct);
        if (homeworks.Count == 0) return;

        var studentId = homeworks[0].StudentId;
        var students = await db.Queryable<Student>()
            .Where(s => s.Id == studentId)
            .Take(1)
            .ToListAsync(ct);
        var grade = students.Count > 0 ? students[0].Grade : (byte)5;
        var subject = homeworks[0].Subject;

        var questions = await db.Queryable<Question>()
            .Where(q => q.HomeworkId == homeworkId)
            .ToListAsync(ct);
        if (questions.Count == 0) return;

        var diagnoses = await db.Queryable<Diagnosis>()
            .Where(d => questions.Select(q => q.Id).Contains(d.QuestionId))
            .ToListAsync(ct);
        var diagByQ = diagnoses.ToDictionary(d => d.QuestionId, d => d);

        foreach (var q in questions)
        {
            try
            {
                var text = BuildContent(q);
                if (string.IsNullOrWhiteSpace(text) || text.Length < 4) continue;
                var hash = Sha256(text);
                var exists = await db.Queryable<QuestionEmbedding>()
                    .Where(x => x.ContentHash == hash)
                    .AnyAsync(ct);
                if (exists) continue;

                var vector = await embedding.EmbedAsync(text, ct);
                diagByQ.TryGetValue(q.Id, out var diag);
                var payload = new
                {
                    standardAnswer = q.StandardAnswer,
                    errorType = diag?.ErrorType,
                    summary = diag?.Summary,
                    questionId = q.Id,
                    homeworkId,
                };

                var row = new QuestionEmbedding
                {
                    SourceType = 1,
                    SourceId = q.Id,
                    Grade = grade,
                    QuestionType = q.QuestionType,
                    Subject = subject,
                    ContentText = text.Length > 3900 ? text[..3900] : text,
                    ContentHash = hash,
                    EmbeddingJson = JsonSerializer.Serialize(vector),
                    PayloadJson = JsonSerializer.Serialize(payload, JsonOpts),
                    CreatedAt = AppClock.ChinaNow,
                    UpdatedAt = AppClock.ChinaNow,
                };
                await db.Insertable(row).ExecuteCommandAsync(ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "写入题向量失败 questionId={QuestionId}", q.Id);
            }
        }
    }

    private static string BuildContent(Question q)
    {
        var sb = new StringBuilder();
        sb.Append(q.Stem?.Trim());
        if (!string.IsNullOrWhiteSpace(q.StandardAnswer))
            sb.Append(" | 答:").Append(q.StandardAnswer.Trim());
        return sb.ToString().Trim();
    }

    private static string Sha256(string text)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
