using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("QuestionEmbeddings")]
public class QuestionEmbedding
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>1=HomeworkQuestion 2=QuestionBank 3=PublicQuestion</summary>
    public byte SourceType { get; set; }

    public long SourceId { get; set; }

    public byte Grade { get; set; }

    public byte QuestionType { get; set; }

    public string Subject { get; set; } = "数学";

    [SugarColumn(Length = 4000)]
    public string ContentText { get; set; } = "";

    [SugarColumn(Length = 64)]
    public string ContentHash { get; set; } = "";

    /// <summary>JSON float array；检索时用 VECTOR / 应用层余弦。</summary>
    [SugarColumn(ColumnDataType = "nvarchar(max)")]
    public string EmbeddingJson { get; set; } = "[]";

    [SugarColumn(IsNullable = true, ColumnDataType = "nvarchar(max)")]
    public string? PayloadJson { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
