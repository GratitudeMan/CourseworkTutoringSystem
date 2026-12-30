using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("Students")]
public class Student
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long UserId { get; set; }
    public string NickName { get; set; } = string.Empty;
    public byte Grade { get; set; } = 5;
    public byte CurrentGradeFocus { get; set; } = 5;

    /// <summary>学期：1=上学期，2=下学期。</summary>
    public byte Semester { get; set; } = 1;

    /// <summary>每日可上传用于分析的图片/文件数量上限（后台可改）。</summary>
    public int DailyAnalysisLimit { get; set; } = 3;

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public User User { get; set; } = null!;
}
