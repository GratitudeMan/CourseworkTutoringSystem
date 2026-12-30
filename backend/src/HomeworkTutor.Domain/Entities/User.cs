using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("Users")]
public class User
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public string OpenId { get; set; } = string.Empty;
    public string? UnionId { get; set; }
    public string? UserName { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? PasswordHash { get; set; }
    public string? NickName { get; set; }
    public string? AvatarUrl { get; set; }
    public byte Role { get; set; } = 1;
    public bool AllowPublicContribute { get; set; }
    /// <summary>是否已关注关联公众号（事件回调 / 接口同步）。</summary>
    public bool OfficialAccountFollowed { get; set; }
    /// <summary>公众号侧 OpenId（与小程序 OpenId 不同）。</summary>
    public string? OfficialAccountOpenId { get; set; }
    public DateTime? OfficialAccountFollowedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [SugarColumn(IsIgnore = true)]
    public Student? Student { get; set; }
}
