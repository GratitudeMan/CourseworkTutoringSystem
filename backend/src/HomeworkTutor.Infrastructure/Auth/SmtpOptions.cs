namespace HomeworkTutor.Infrastructure.Auth;

public class SmtpOptions
{
    public const string SectionName = "Smtp";

    /// <summary>是否启用真实发信；关闭时邮箱验证码固定为 123456。</summary>
    public bool Enabled { get; set; }

    public string Host { get; set; } = "smtp.sina.com";
    public int Port { get; set; } = 465;
    public bool EnableSsl { get; set; } = true;

    /// <summary>发件账号（完整邮箱）。</summary>
    public string UserName { get; set; } = "";

    /// <summary>邮箱密码或授权码。</summary>
    public string Password { get; set; } = "";

    /// <summary>发件人显示名；为空则用 UserName。</summary>
    public string FromName { get; set; } = "课业辅导";

    /// <summary>发件地址；为空则用 UserName。</summary>
    public string FromAddress { get; set; } = "";
}
