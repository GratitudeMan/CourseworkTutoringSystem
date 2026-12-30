using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("VectorDocuments")]
public class VectorDocument
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long PublicQuestionId { get; set; }
    public byte DocType { get; set; }
    public string ContentText { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public long QdrantPointId { get; set; }
    public string QdrantCollection { get; set; } = "public_questions";
    public DateTime? IndexedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public PublicQuestion PublicQuestion { get; set; } = null!;
}
