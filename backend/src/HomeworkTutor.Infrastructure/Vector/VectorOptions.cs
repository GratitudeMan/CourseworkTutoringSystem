namespace HomeworkTutor.Infrastructure.Vector;

public class QdrantOptions
{
    public const string SectionName = "Qdrant";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 6334;
    public bool UseTls { get; set; }
    public string CollectionName { get; set; } = "public_questions";
    public int VectorSize { get; set; } = 1536;
}

public class EmbeddingOptions
{
    public const string SectionName = "Embedding";

    public string Provider { get; set; } = "deepseek";
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.deepseek.com";
    public string Model { get; set; } = "deepseek-chat";
    public int Dimensions { get; set; } = 1536;
}

public class VectorIndexOptions
{
    public const string SectionName = "VectorIndex";

    /// <summary>每日 UTC 整点把公共题同步到 SQL QuestionEmbeddings（默认 18 ≈ 北京次日 02:00）。</summary>
    public int DailyRunHourUtc { get; set; } = 18;
    public int BatchSize { get; set; } = 50;
}
