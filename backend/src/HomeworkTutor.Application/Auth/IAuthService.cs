namespace HomeworkTutor.Application.Auth;

public record AuthUserDto(
    long Id,
    string? NickName,
    bool HasStudent,
    long StudentId,
    string? AvatarUrl = null,
    string? Phone = null,
    string? UserName = null,
    string? Email = null,
    bool HasPassword = false,
    bool FollowedOfficialAccount = false);

public record LoginResponse(string Token, int ExpiresIn, AuthUserDto User);

public record CaptchaResponse(string CaptchaId, string ImageBase64);

public interface IAuthService
{
    Task<LoginResponse> DevLoginAsync(string? openId, CancellationToken ct);
    /// <param name="loginCode">wx.login 的 code</param>
    /// <param name="phoneCode">getPhoneNumber 返回的动态令牌（优先）</param>
    /// <param name="phone">开发兜底：无手机号组件权限时手工传入</param>
    Task<LoginResponse> WeChatLoginAsync(
        string loginCode,
        string? phoneCode,
        string? nickName,
        string? avatarUrl,
        string? phone,
        CancellationToken ct);
    CaptchaResponse CreateCaptcha();
    /// <param name="account">手机号 / 邮箱 / 用户名</param>
    Task<LoginResponse> PasswordLoginAsync(
        string account,
        string password,
        string captchaId,
        string captchaCode,
        CancellationToken ct);

    /// <summary>首次设置登录密码（已设置过则需走修改密码）。</summary>
    Task<AuthUserDto> SetPasswordAsync(long userId, string password, CancellationToken ct);

    Task SendSmsCodeAsync(string phone, CancellationToken ct);
    Task<LoginResponse> PhoneLoginAsync(string phone, string smsCode, CancellationToken ct);
    Task SendEmailCodeAsync(string email, CancellationToken ct);
    Task<LoginResponse> EmailLoginAsync(string email, string emailCode, CancellationToken ct);
    Task<LoginResponse> RefreshAsync(long userId, CancellationToken ct);
    Task<AuthUserDto> GetMeAsync(long userId, CancellationToken ct);

    /// <summary>更新手机号 / 用户名（账号联系方式）。</summary>
    Task<AuthUserDto> UpdateAccountAsync(
        long userId,
        string? phone,
        string? userName,
        CancellationToken ct);
}

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    long UserId { get; }
    long StudentId { get; }
    string? OpenId { get; }
}
