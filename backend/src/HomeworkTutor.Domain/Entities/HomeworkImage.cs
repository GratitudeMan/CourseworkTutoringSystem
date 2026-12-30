using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("HomeworkImages")]
public class HomeworkImage
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long HomeworkId { get; set; }
    public string OssKey { get; set; } = string.Empty;
    public string OssUrl { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public Homework Homework { get; set; } = null!;
}
