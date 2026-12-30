using System.Text.Json;
using HomeworkTutor.Application.Vector;

namespace HomeworkTutor.Infrastructure.Vector;

/// <summary>
/// 基于 SQL <c>QuestionEmbeddings</c>（SourceType=3 公共题）做 RAG 检索，不再查 Qdrant。
/// </summary>
public class RagRetrievalService(IQuestionSimilaritySearch similaritySearch) : IRagRetrievalService
{
    private const byte SourceTypePublicQuestion = 3;

    public async Task<IReadOnlyList<RagHit>> SearchAsync(RagQuery query, CancellationToken ct = default)
    {
        var topK = Math.Clamp(query.TopK, 1, 20);
        // 多取一些再按 SourceType / DocType 过滤
        var raw = await similaritySearch.SearchAsync(
            query.QueryText,
            query.Grade,
            questionType: null,
            query.Subject,
            topK: Math.Min(60, topK * 6),
            ct);

        var hits = new List<RagHit>();
        foreach (var h in raw)
        {
            if (h.SourceType != SourceTypePublicQuestion) continue;

            var docType = ParseDocType(h.PayloadJson) ?? VectorDocType.Question;
            if (query.DocType is not null && docType != query.DocType.Value) continue;

            var payload = ParsePayload(h, docType);
            hits.Add(new RagHit(h.SourceId, docType, h.Score, h.ContentText, payload));
            if (hits.Count >= topK) break;
        }

        return hits;
    }

    private static VectorDocType? ParseDocType(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            if (doc.RootElement.TryGetProperty("docType", out var el) &&
                el.TryGetByte(out var b) &&
                Enum.IsDefined(typeof(VectorDocType), b))
                return (VectorDocType)b;
        }
        catch
        {
            /* ignore */
        }

        return null;
    }

    private static VectorDocumentPayload ParsePayload(QuestionSimilarityHit hit, VectorDocType docType)
    {
        byte grade = 0;
        byte questionType = 0;
        byte difficulty = 0;
        string subject = "";
        decimal? wrongRate = null;
        string stemPreview = hit.ContentText.Length > 120
            ? hit.ContentText[..120]
            : hit.ContentText;
        string[] knowledgePoints = [];

        if (!string.IsNullOrWhiteSpace(hit.PayloadJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(hit.PayloadJson);
                var root = doc.RootElement;
                if (root.TryGetProperty("grade", out var g) && g.TryGetByte(out var gb)) grade = gb;
                if (root.TryGetProperty("questionType", out var qt) && qt.TryGetByte(out var qtb))
                    questionType = qtb;
                if (root.TryGetProperty("difficulty", out var d) && d.TryGetByte(out var db))
                    difficulty = db;
                if (root.TryGetProperty("subject", out var s))
                    subject = s.GetString() ?? "";
                if (root.TryGetProperty("wrongRate", out var wr) && wr.ValueKind == JsonValueKind.Number)
                    wrongRate = wr.GetDecimal();
                if (root.TryGetProperty("stemPreview", out var sp))
                    stemPreview = sp.GetString() ?? stemPreview;
            }
            catch
            {
                /* keep defaults */
            }
        }

        return new VectorDocumentPayload(
            hit.SourceId,
            docType,
            subject,
            grade,
            questionType,
            difficulty,
            knowledgePoints,
            wrongRate,
            stemPreview);
    }
}
