namespace HomeworkTutor.Infrastructure.Auth;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "HomeworkTutor";
    public string Audience { get; set; } = "HomeworkTutorApp";
    public string SigningKey { get; set; } = string.Empty;
    public int ExpireMinutes { get; set; } = 10080;
}

public class AuthOptions
{
    public const string SectionName = "Auth";

    public bool AllowDevLogin { get; set; } = true;
}

public class WeChatMiniProgramOptions
{
    public const string SectionName = "WeChat:MiniProgram";

    public string AppId { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;
}

/// <summary>关联公众号（关注引导 / 事件回调）。个人订阅号也可配服务器 URL 收关注事件。</summary>
public class WeChatOfficialAccountOptions
{
    public const string SectionName = "WeChat:OfficialAccount";

    /// <summary>是否启用小程序内关注引导。</summary>
    public bool Enabled { get; set; }

    /// <summary>公众号原始 ID，如 gh_xxxx（openOfficialAccountProfile 用）。</summary>
    public string OriginalId { get; set; } = string.Empty;

    /// <summary>展示名称。</summary>
    public string DisplayName { get; set; } = "课业助手";

    /// <summary>公众号 AppId / Secret（事件回调里查用户信息、同步关注状态）。</summary>
    public string AppId { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>消息服务器 Token（URL 接入校验）。</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>关注二维码图片完整 URL（或 /static/... 相对路径由前端拼）。</summary>
    public string QrCodeUrl { get; set; } = string.Empty;

    public string GuideTitle { get; set; } = "关注公众号";
    public string GuideSubtitle { get; set; } = "获取学情周报与复习要点；分析完成后也可在小程序内查看结果";
}

public static class AuthClaimTypes
{
    public const string UserId = "user_id";
    public const string StudentId = "student_id";
    public const string OpenId = "openid";
}
