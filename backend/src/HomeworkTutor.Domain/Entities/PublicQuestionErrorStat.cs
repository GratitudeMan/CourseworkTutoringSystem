using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("PublicQuestionErrorStats")]
public class PublicQuestionErrorStat
{
    [SugarColumn(IsPrimaryKey = true)]
    public long PublicQuestionId { get; set; }

    [SugarColumn(IsPrimaryKey = true)]
    public byte ErrorType { get; set; }

    public int OccurrenceCount { get; set; }
    public DateTime UpdatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public PublicQuestion PublicQuestion { get; set; } = null!;
}
