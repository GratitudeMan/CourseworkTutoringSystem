using HomeworkTutor.Application.Vector;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using Qdrant.Client.Grpc;

namespace HomeworkTutor.Infrastructure.Vector;

public class QdrantVectorStoreService : IVectorStoreService, IAsyncDisposable
{
    private readonly QdrantClient _client;
    private readonly QdrantOptions _options;
    private readonly ILogger<QdrantVectorStoreService> _logger;

    public QdrantVectorStoreService(IOptions<QdrantOptions> options, ILogger<QdrantVectorStoreService> logger)
    {
        _options = options.Value;
        _logger = logger;
        _client = new QdrantClient(_options.Host, _options.Port, _options.UseTls);
    }

    public async Task EnsureCollectionAsync(CancellationToken ct = default)
    {
        var exists = await _client.CollectionExistsAsync(_options.CollectionName, cancellationToken: ct);
        if (exists) return;

        await _client.CreateCollectionAsync(
            _options.CollectionName,
            new VectorParams { Size = (ulong)_options.VectorSize, Distance = Distance.Cosine },
            cancellationToken: ct);

        _logger.LogInformation("已创建 Qdrant 集合 {Collection}", _options.CollectionName);
    }

    public async Task UpsertAsync(long pointId, float[] vector, VectorDocumentPayload payload, CancellationToken ct = default)
    {
        var point = new PointStruct
        {
            Id = (ulong)pointId,
            Vectors = vector,
            Payload =
            {
                ["public_question_id"] = payload.PublicQuestionId,
                ["doc_type"] = (long)payload.DocType,
                ["subject"] = payload.Subject,
                ["grade"] = payload.Grade,
                ["question_type"] = payload.QuestionType,
                ["difficulty"] = payload.Difficulty,
                ["knowledge_points"] = string.Join(",", payload.KnowledgePoints),
                ["wrong_rate"] = payload.WrongRate.HasValue ? (double)payload.WrongRate.Value : 0d,
                ["stem_preview"] = payload.StemPreview
            }
        };

        await _client.UpsertAsync(_options.CollectionName, [point], cancellationToken: ct);
    }

    public async Task<IReadOnlyList<(long PointId, float Score, VectorDocumentPayload Payload)>> SearchAsync(
        float[] queryVector,
        int topK,
        VectorDocType? docType = null,
        byte? grade = null,
        CancellationToken ct = default)
    {
        var conditions = new List<Condition>();
        if (docType.HasValue)
        {
            conditions.Add(new Condition
            {
                Field = new FieldCondition
                {
                    Key = "doc_type",
                    Match = new Match { Integer = (long)docType.Value }
                }
            });
        }

        if (grade.HasValue)
        {
            conditions.Add(new Condition
            {
                Field = new FieldCondition
                {
                    Key = "grade",
                    Match = new Match { Integer = grade.Value }
                }
            });
        }

        Filter? filter = conditions.Count == 0 ? null : new Filter { Must = { conditions } };

        var results = await _client.SearchAsync(
            _options.CollectionName,
            queryVector,
            filter: filter,
            limit: (ulong)topK,
            cancellationToken: ct);

        return results.Select(r => (
            PointId: (long)r.Id.Num,
            Score: r.Score,
            Payload: MapPayload(r.Payload)
        )).ToList();
    }

    private static VectorDocumentPayload MapPayload(Google.Protobuf.Collections.MapField<string, Value> payload)
    {
        long GetLong(string key) => payload.TryGetValue(key, out var v) ? (long)v.IntegerValue : 0;
        string GetStr(string key) => payload.TryGetValue(key, out var v) ? v.StringValue : string.Empty;

        var kp = GetStr("knowledge_points");
        return new VectorDocumentPayload(
            GetLong("public_question_id"),
            (VectorDocType)(byte)GetLong("doc_type"),
            GetStr("subject"),
            (byte)GetLong("grade"),
            (byte)GetLong("question_type"),
            (byte)GetLong("difficulty"),
            string.IsNullOrEmpty(kp) ? [] : kp.Split(',', StringSplitOptions.RemoveEmptyEntries),
            payload.TryGetValue("wrong_rate", out var wr) ? (decimal?)wr.DoubleValue : null,
            GetStr("stem_preview"));
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}
