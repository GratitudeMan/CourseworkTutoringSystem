using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("StudentDailyAnalysisUsages")]
public class StudentDailyAnalysisUsage
{
    [SugarColumn(IsPrimaryKey = true)]
    public long StudentId { get; set; }

    [SugarColumn(IsPrimaryKey = true)]
    public DateTime UsageDate { get; set; }

    public int UploadCount { get; set; }

    public DateTime UpdatedAt { get; set; }
}
