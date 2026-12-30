using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

/// <summary>关注事件到达时尚无小程序用户时暂存，登录后按 UnionId / OA OpenId 合并。</summary>
[SugarTable("OfficialAccountPendingFollows")]
public class OfficialAccountPendingFollow
{
    [SugarColumn(IsPrimaryKey = true, Length = 64)]
    public string OfficialAccountOpenId { get; set; } = string.Empty;

    [SugarColumn(IsNullable = true, Length = 64)]
    public string? UnionId { get; set; }

    public bool Followed { get; set; } = true;
    public DateTime UpdatedAt { get; set; }
}
