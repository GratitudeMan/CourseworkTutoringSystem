using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("PublicQuestions")]
public class PublicQuestion
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public string PublicCode { get; set; } = string.Empty;
    public string Subject { get; set; } = "数学";
    public byte Grade { get; set; }
    public byte QuestionType { get; set; }
    public string Stem { get; set; } = string.Empty;
    public string StemHash { get; set; } = string.Empty;
    public string? OptionsJson { get; set; }
    public string? StandardAnswer { get; set; }
    public string? AnswerKeyPoints { get; set; }
    public byte Difficulty { get; set; } = 3;
    public byte SourceType { get; set; } = 1;
    public byte PublishStatus { get; set; }

    [SugarColumn(DecimalDigits = 2)]
    public decimal? QualityScore { get; set; }

    [SugarColumn(DecimalDigits = 4)]
    public decimal? OcrConfidence { get; set; }

    public int ContributionCount { get; set; } = 1;
    public int UsageCount { get; set; }

    [SugarColumn(DecimalDigits = 4)]
    public decimal? WrongRate { get; set; }

    public string? CropImageKey { get; set; }
    public DateTime? IndexedAt { get; set; }
    public string? QdrantPointIds { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public ICollection<VectorDocument> VectorDocuments { get; set; } = [];
}
