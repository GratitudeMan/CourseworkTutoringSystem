using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.OfficialAccount;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Domain;
using HomeworkTutor.Infrastructure.Auth;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Services;

public class AuthService(
    ISqlSugarClient db,
    IHttpClientFactory httpClientFactory,
    IOptions<JwtOptions> jwtOptions,
    IOptions<AuthOptions> authOptions,
    IOptions<WeChatMiniProgramOptions> weChatOptions,
    IOptions<SmtpOptions> smtpOptions,
    ICaptchaStore captchaStore,
    ISmsCodeStore smsCodeStore,
    IEmailCodeStore emailCodeStore,
    IEmailSender emailSender,
    IOfficialAccountService officialAccountService,
    ILogger<AuthService> logger) : IAuthService
{
    private const string DefaultDevOpenId = "dev_openid_001";
    private static readonly Regex PhoneRegex = new(@"^1\d{10}$", RegexOptions.Compiled);
    private static readonly Regex EmailRegex = new(
        @"^[^@\s]+@[^@\s]+\.[^@\s]+$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly SemaphoreSlim WxTokenLock = new(1, 1);
    private static string? s_wxAccessToken;
    private static DateTime s_wxAccessTokenExpiresUtc = DateTime.MinValue;

    public CaptchaResponse CreateCaptcha()
    {
        var (id, code) = captchaStore.Create(TimeSpan.FromMinutes(5));
        return new CaptchaResponse(id, CaptchaImage.ToSvgDataUrl(code));
    }

    public async Task<LoginResponse> DevLoginAsync(string? openId, CancellationToken ct)
    {
        if (!authOptions.Value.AllowDevLogin)
            throw new InvalidOperationException("Dev login is disabled");

        await EnsureDemoPasswordUserAsync(ct);
        var oid = string.IsNullOrWhiteSpace(openId) ? DefaultDevOpenId : openId.Trim();
        return await IssueForOpenIdAsync(oid, null, null, null, null, ct);
    }

    public async Task<LoginResponse> WeChatLoginAsync(
        string loginCode,
        string? phoneCode,
        string? nickName,
        string? avatarUrl,
        string? phone,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(loginCode))
            throw new ArgumentException("code 不能为空");

        var wx = weChatOptions.Value;
        if (string.IsNullOrWhiteSpace(wx.AppId) || string.IsNullOrWhiteSpace(wx.AppSecret))
            throw new InvalidOperationException("微信小程序未配置 AppId/AppSecret");

        var client = httpClientFactory.CreateClient();
        var url =
            $"https://api.weixin.qq.com/sns/jscode2session?appid={Uri.EscapeDataString(wx.AppId)}" +
            $"&secret={Uri.EscapeDataString(wx.AppSecret)}" +
            $"&js_code={Uri.EscapeDataString(loginCode.Trim())}" +
            "&grant_type=authorization_code";

        var session = await client.GetFromJsonAsync<WxSessionResponse>(url, ct)
                      ?? throw new InvalidOperationException("微信登录响应为空");

        if (session.ErrCode is > 0)
            throw new InvalidOperationException($"微信登录失败: {session.ErrMsg ?? session.ErrCode.ToString()}");

        if (string.IsNullOrWhiteSpace(session.OpenId))
            throw new InvalidOperationException("微信未返回 openid");

        // 手机号：企业主体可用微信组件；个人主体常不可用 → 允许仅 OpenId 登录，前端再引导绑手机
        string? resolvedPhone = null;
        if (!string.IsNullOrWhiteSpace(phoneCode))
        {
            try
            {
                resolvedPhone = await ResolvePhoneByWeChatCodeAsync(client, phoneCode.Trim(), ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "微信手机号组件换号失败，降级为无手机号登录");
            }
        }
        else if (!string.IsNullOrWhiteSpace(phone))
        {
            resolvedPhone = NormalizePhone(phone);
        }

        var displayNick = NormalizeWxNickName(nickName)
                          ?? (resolvedPhone is not null ? $"用户{resolvedPhone[^4..]}" : null)
                          ?? "微信用户";

        return await IssueForOpenIdAsync(
            session.OpenId,
            session.UnionId,
            displayNick,
            avatarUrl,
            resolvedPhone,
            ct);
    }

    private static string? NormalizeWxNickName(string? nickName)
    {
        var n = nickName?.Trim();
        if (string.IsNullOrEmpty(n)) return null;
        if (n is "微信用户" or "WeChat User") return null;
        return n.Length > 64 ? n[..64] : n;
    }

    private async Task<string> ResolvePhoneByWeChatCodeAsync(
        HttpClient client,
        string phoneCode,
        CancellationToken ct)
    {
        var accessToken = await GetWeChatAccessTokenAsync(client, ct);
        var api =
            $"https://api.weixin.qq.com/wxa/business/getuserphonenumber?access_token={Uri.EscapeDataString(accessToken)}";
        using var resp = await client.PostAsJsonAsync(api, new { code = phoneCode }, ct);
        var body = await resp.Content.ReadFromJsonAsync<WxPhoneNumberResponse>(cancellationToken: ct)
                   ?? throw new InvalidOperationException("微信手机号接口无响应");
        if (body.ErrCode is > 0)
            throw new InvalidOperationException($"获取手机号失败: {body.ErrMsg ?? body.ErrCode.ToString()}");

        var pure = body.PhoneInfo?.PurePhoneNumber?.Trim()
                   ?? body.PhoneInfo?.PhoneNumber?.Trim();
        var normalized = NormalizePhone(pure);
        if (normalized is null)
            throw new InvalidOperationException("微信未返回有效手机号");
        return normalized;
    }

    private async Task<string> GetWeChatAccessTokenAsync(HttpClient client, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(s_wxAccessToken)
            && DateTime.UtcNow < s_wxAccessTokenExpiresUtc)
            return s_wxAccessToken!;

        await WxTokenLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(s_wxAccessToken)
                && DateTime.UtcNow < s_wxAccessTokenExpiresUtc)
                return s_wxAccessToken!;

            var wx = weChatOptions.Value;
            var url =
                "https://api.weixin.qq.com/cgi-bin/token?grant_type=client_credential" +
                $"&appid={Uri.EscapeDataString(wx.AppId)}" +
                $"&secret={Uri.EscapeDataString(wx.AppSecret)}";
            var token = await client.GetFromJsonAsync<WxAccessTokenResponse>(url, ct)
                        ?? throw new InvalidOperationException("获取微信 access_token 失败");
            if (token.ErrCode is > 0 || string.IsNullOrWhiteSpace(token.AccessToken))
                throw new InvalidOperationException(
                    $"获取微信 access_token 失败: {token.ErrMsg ?? token.ErrCode?.ToString()}");

            var expireSec = token.ExpiresIn is > 120 ? token.ExpiresIn.Value - 120 : 300;
            s_wxAccessToken = token.AccessToken;
            s_wxAccessTokenExpiresUtc = DateTime.UtcNow.AddSeconds(expireSec);
            return s_wxAccessToken;
        }
        finally
        {
            WxTokenLock.Release();
        }
    }

    public async Task<LoginResponse> PasswordLoginAsync(
        string account,
        string password,
        string captchaId,
        string captchaCode,
        CancellationToken ct)
    {
        await EnsureDemoPasswordUserAsync(ct);

        if (!captchaStore.ValidateAndConsume(captchaId, captchaCode))
            throw new ArgumentException("验证码错误或已过期");

        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("请输入账号和密码");

        var user = await FindUserByAccountAsync(account.Trim(), ct);
        if (user is null || string.IsNullOrWhiteSpace(user.PasswordHash))
            throw new ArgumentException("账号或密码错误");
        if (!PasswordHasher.Verify(password, user.PasswordHash))
            throw new ArgumentException("账号或密码错误");

        return await IssueForUserAsync(user, ct);
    }

    public async Task<AuthUserDto> SetPasswordAsync(long userId, string password, CancellationToken ct)
    {
        if (userId <= 0)
            throw new ArgumentException("未登录");

        var pwd = password ?? "";
        if (pwd.Length is < 6 or > 64)
            throw new ArgumentException("密码长度为 6–64 位");

        var users = await db.Queryable<User>()
            .Where(u => u.Id == userId)
            .Take(1)
            .ToListAsync(ct);
        if (users.Count == 0)
            throw new ArgumentException("用户不存在");

        var user = users[0];
        if (!string.IsNullOrWhiteSpace(user.PasswordHash))
            throw new InvalidOperationException("已设置过登录密码，请使用修改密码");

        user.PasswordHash = PasswordHasher.Hash(pwd);
        user.UpdatedAt = AppClock.ChinaNow;
        await db.Updateable(user)
            .UpdateColumns(x => new { x.PasswordHash, x.UpdatedAt })
            .ExecuteCommandAsync(ct);

        var studentId = await ResolveStudentIdAsync(userId, ct);
        return ToAuthUserDto(user, studentId);
    }

    /// <summary>按手机号 / 邮箱 / 用户名查找用户（用于密码登录）。</summary>
    private async Task<User?> FindUserByAccountAsync(string account, CancellationToken ct)
    {
        if (PhoneRegex.IsMatch(account))
        {
            var phone = NormalizePhone(account)!;
            var byPhone = await db.Queryable<User>()
                .Where(u => u.Phone == phone)
                .Take(1)
                .ToListAsync(ct);
            if (byPhone.Count > 0) return byPhone[0];
        }

        if (account.Contains('@', StringComparison.Ordinal))
        {
            var email = NormalizeEmail(account);
            if (EmailRegex.IsMatch(email))
            {
                var byEmail = await db.Queryable<User>()
                    .Where(u => u.Email == email)
                    .Take(1)
                    .ToListAsync(ct);
                if (byEmail.Count > 0) return byEmail[0];
            }
        }

        var byName = await db.Queryable<User>()
            .Where(u => u.UserName == account)
            .Take(1)
            .ToListAsync(ct);
        return byName.Count > 0 ? byName[0] : null;
    }

    public Task SendSmsCodeAsync(string phone, CancellationToken ct)
    {
        var p = phone?.Trim() ?? "";
        if (!PhoneRegex.IsMatch(p))
            throw new ArgumentException("手机号格式不正确");

        // 同号限频：60 秒间隔 + 每日最多 10 次（SmsCodeStore）
        smsCodeStore.Issue(p, TimeSpan.FromMinutes(5));
        // MVP：验证码固定 123456，不真实发短信
        return Task.CompletedTask;
    }

    public async Task<LoginResponse> PhoneLoginAsync(string phone, string smsCode, CancellationToken ct)
    {
        var p = phone?.Trim() ?? "";
        if (!PhoneRegex.IsMatch(p))
            throw new ArgumentException("手机号格式不正确");
        if (!smsCodeStore.ValidateAndConsume(p, smsCode ?? ""))
            throw new ArgumentException("短信验证码错误或已过期");

        await EnsureDemoPasswordUserAsync(ct);

        var users = await db.Queryable<User>()
            .Where(u => u.Phone == p)
            .Take(1)
            .ToListAsync(ct);

        User user;
        var now = AppClock.ChinaNow;
        if (users.Count == 0)
        {
            user = new User
            {
                OpenId = $"phone_{p}",
                Phone = p,
                UserName = p,
                NickName = $"用户{p[^4..]}",
                Role = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            try
            {
                user.Id = await db.Insertable(user).ExecuteReturnIdentityAsync(ct);
            }
            catch (Exception ex) when (ex.Message.Contains("Invalid column", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("请先执行 database/007_user_login_fields.sql 以支持手机号登录落库");
            }
        }
        else
        {
            user = users[0];
            // 每次手机号登录回写手机号与活跃时间，保证库中有完整登录身份
            var dirty = false;
            if (!string.Equals(user.Phone, p, StringComparison.Ordinal))
            {
                user.Phone = p;
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(user.NickName))
            {
                user.NickName = $"用户{p[^4..]}";
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(user.OpenId))
            {
                user.OpenId = $"phone_{p}";
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(user.UserName))
            {
                user.UserName = p;
                dirty = true;
            }
            user.UpdatedAt = now;
            dirty = true;
            if (dirty)
            {
                await db.Updateable(user)
                    .UpdateColumns(x => new { x.Phone, x.NickName, x.OpenId, x.UserName, x.UpdatedAt })
                    .ExecuteCommandAsync(ct);
            }
        }

        return await IssueForUserAsync(user, ct);
    }

    public async Task SendEmailCodeAsync(string email, CancellationToken ct)
    {
        var e = NormalizeEmail(email);
        if (!EmailRegex.IsMatch(e))
            throw new ArgumentException("邮箱格式不正确");

        var smtp = smtpOptions.Value;
        var smtpReady = smtp.Enabled
                        && !string.IsNullOrWhiteSpace(smtp.UserName)
                        && !string.IsNullOrWhiteSpace(smtp.Password);
        var code = emailCodeStore.Issue(e, TimeSpan.FromMinutes(5), fixedDevCode: !smtpReady);

        if (!smtpReady)
        {
            logger.LogInformation("SMTP disabled; email code for {Email} is fixed 123456", e);
            return;
        }

        var subject = "【课业辅导】登录验证码";
        var body =
            $"您的登录验证码是：{code}\n\n" +
            "5 分钟内有效，请勿泄露给他人。\n" +
            "如非本人操作，请忽略本邮件。\n\n" +
            "—— 课业辅导";
        try
        {
            await emailSender.SendAsync(e, subject, body, ct);
        }
        catch
        {
            emailCodeStore.UndoIssue(e);
            throw;
        }
    }

    public async Task<LoginResponse> EmailLoginAsync(string email, string emailCode, CancellationToken ct)
    {
        var e = NormalizeEmail(email);
        if (!EmailRegex.IsMatch(e))
            throw new ArgumentException("邮箱格式不正确");
        if (!emailCodeStore.ValidateAndConsume(e, emailCode ?? ""))
            throw new ArgumentException("邮箱验证码错误或已过期");

        await EnsureDemoPasswordUserAsync(ct);

        var users = await db.Queryable<User>()
            .Where(u => u.Email == e)
            .Take(1)
            .ToListAsync(ct);

        User user;
        var now = AppClock.ChinaNow;
        if (users.Count == 0)
        {
            var local = e.Split('@')[0];
            var nick = string.IsNullOrWhiteSpace(local) ? "邮箱用户" : local;
            if (nick.Length > 16) nick = nick[..16];
            user = new User
            {
                OpenId = $"email_{e}",
                Email = e,
                UserName = e,
                NickName = nick,
                Role = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            try
            {
                user.Id = await db.Insertable(user).ExecuteReturnIdentityAsync(ct);
            }
            catch (Exception ex) when (ex.Message.Contains("Invalid column", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("请先执行 database/014_user_email.sql 以支持邮箱登录落库");
            }
        }
        else
        {
            user = users[0];
            var dirty = false;
            if (!string.Equals(user.Email, e, StringComparison.OrdinalIgnoreCase))
            {
                user.Email = e;
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(user.OpenId))
            {
                user.OpenId = $"email_{e}";
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(user.UserName))
            {
                user.UserName = e;
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(user.NickName))
            {
                user.NickName = e.Split('@')[0];
                dirty = true;
            }
            user.UpdatedAt = now;
            dirty = true;
            if (dirty)
            {
                await db.Updateable(user)
                    .UpdateColumns(x => new { x.Email, x.OpenId, x.UserName, x.NickName, x.UpdatedAt })
                    .ExecuteCommandAsync(ct);
            }
        }

        return await IssueForUserAsync(user, ct);
    }

    private static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    public async Task<LoginResponse> RefreshAsync(long userId, CancellationToken ct)
    {
        if (userId <= 0)
            throw new ArgumentException("未登录");

        var users = await db.Queryable<User>()
            .Where(u => u.Id == userId)
            .Take(1)
            .ToListAsync(ct);
        if (users.Count == 0)
            throw new ArgumentException("用户不存在");

        return await IssueForUserAsync(users[0], ct);
    }

    public async Task<AuthUserDto> GetMeAsync(long userId, CancellationToken ct)
    {
        if (userId <= 0)
            throw new ArgumentException("未登录");

        var users = await db.Queryable<User>()
            .Where(u => u.Id == userId)
            .Take(1)
            .ToListAsync(ct);
        if (users.Count == 0)
            throw new ArgumentException("用户不存在");

        var user = users[0];
        try
        {
            await officialAccountService.RefreshStatusAsync(userId, ct);
            var refreshed = await db.Queryable<User>().Where(u => u.Id == userId).Take(1).ToListAsync(ct);
            if (refreshed.Count > 0) user = refreshed[0];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "GetMe 刷新公众号关注失败 userId={UserId}", userId);
        }

        var studentId = await ResolveStudentIdAsync(userId, ct);
        return ToAuthUserDto(user, studentId);
    }

    public async Task<AuthUserDto> UpdateAccountAsync(
        long userId,
        string? phone,
        string? userName,
        CancellationToken ct)
    {
        if (userId <= 0)
            throw new ArgumentException("未登录");

        var users = await db.Queryable<User>()
            .Where(u => u.Id == userId)
            .Take(1)
            .ToListAsync(ct);
        if (users.Count == 0)
            throw new ArgumentException("用户不存在");

        var user = users[0];
        var dirty = false;

        if (phone is not null)
        {
            var phoneNorm = NormalizePhone(phone);
            if (phoneNorm is null)
                throw new ArgumentException("请填写手机号");
            if (!string.Equals(user.Phone, phoneNorm, StringComparison.Ordinal))
            {
                await EnsurePhoneAvailableAsync(phoneNorm, userId, ct);
                user.Phone = phoneNorm;
                dirty = true;
            }
        }

        if (userName is not null)
        {
            var name = userName.Trim();
            if (name.Length is < 2 or > 64)
                throw new ArgumentException("用户名长度为 2–64 字");
            if (!string.Equals(user.UserName, name, StringComparison.Ordinal))
            {
                user.UserName = name.Length > 64 ? name[..64] : name;
                if (string.IsNullOrWhiteSpace(user.NickName))
                    user.NickName = user.UserName;
                dirty = true;
            }
        }

        if (dirty)
        {
            user.UpdatedAt = AppClock.ChinaNow;
            await db.Updateable(user)
                .UpdateColumns(x => new { x.Phone, x.UserName, x.NickName, x.UpdatedAt })
                .ExecuteCommandAsync(ct);
        }

        var studentId = await ResolveStudentIdAsync(userId, ct);
        return ToAuthUserDto(user, studentId);
    }

    private async Task<long> ResolveStudentIdAsync(long userId, CancellationToken ct)
    {
        var students = await db.Queryable<Student>()
            .Where(s => s.UserId == userId)
            .OrderBy(s => s.Id)
            .Take(1)
            .ToListAsync(ct);
        return students.Count > 0 ? students[0].Id : 0L;
    }

    private static AuthUserDto ToAuthUserDto(User user, long studentId) =>
        new(
            user.Id,
            user.NickName,
            studentId > 0,
            studentId,
            user.AvatarUrl,
            user.Phone,
            user.UserName,
            user.Email,
            !string.IsNullOrWhiteSpace(user.PasswordHash),
            user.OfficialAccountFollowed);

    private async Task EnsureDemoPasswordUserAsync(CancellationToken ct)
    {
        try
        {
            var users = await db.Queryable<User>()
                .Where(u => u.Id == 1)
                .Take(1)
                .ToListAsync(ct);
            if (users.Count == 0) return;
            var u = users[0];
            var dirty = false;
            if (string.IsNullOrWhiteSpace(u.UserName))
            {
                u.UserName = "demo";
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(u.Phone))
            {
                u.Phone = "13800000001";
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(u.PasswordHash))
            {
                u.PasswordHash = PasswordHasher.Hash("Demo123!");
                dirty = true;
            }
            if (!dirty) return;
            u.UpdatedAt = AppClock.ChinaNow;
            await db.Updateable(u)
                .UpdateColumns(x => new { x.UserName, x.Phone, x.PasswordHash, x.UpdatedAt })
                .ExecuteCommandAsync(ct);
        }
        catch
        {
            // 列未迁移时忽略，登录接口会报错提示执行 SQL
        }
    }

    private async Task<LoginResponse> IssueForOpenIdAsync(
        string openId,
        string? unionId,
        string? nickName,
        string? avatarUrl,
        string? phone,
        CancellationToken ct)
    {
        var users = await db.Queryable<User>()
            .Where(u => u.OpenId == openId)
            .Take(1)
            .ToListAsync(ct);

        User user;
        var now = AppClock.ChinaNow;
        var name = string.IsNullOrWhiteSpace(nickName) ? null : nickName.Trim();
        if (name is { Length: > 64 }) name = name[..64];
        var avatar = string.IsNullOrWhiteSpace(avatarUrl) ? null : avatarUrl.Trim();
        if (avatar is { Length: > 512 }) avatar = avatar[..512];
        var phoneNorm = NormalizePhone(phone);

        if (users.Count == 0 && phoneNorm is not null)
        {
            // 手机号已存在（短信登录等）：绑定微信 OpenId，避免重复账号
            var byPhone = await db.Queryable<User>()
                .Where(u => u.Phone == phoneNorm)
                .Take(1)
                .ToListAsync(ct);
            if (byPhone.Count > 0)
                users = byPhone;
        }

        if (users.Count == 0)
        {
            var displayName = name ?? (phoneNorm is null ? "微信用户" : $"用户{phoneNorm[^4..]}");
            if (displayName.Length > 64) displayName = displayName[..64];
            user = new User
            {
                OpenId = openId,
                UnionId = unionId,
                NickName = displayName,
                UserName = displayName,
                Phone = phoneNorm,
                AvatarUrl = avatar,
                Role = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            user.Id = await db.Insertable(user).ExecuteReturnIdentityAsync(ct);
        }
        else
        {
            user = users[0];
            var dirty = false;
            if (!string.Equals(user.OpenId, openId, StringComparison.Ordinal))
            {
                user.OpenId = openId;
                dirty = true;
            }
            if (!string.IsNullOrWhiteSpace(unionId) && user.UnionId != unionId)
            {
                user.UnionId = unionId;
                dirty = true;
            }
            if (!string.IsNullOrWhiteSpace(name)
                && !string.Equals(user.NickName, name, StringComparison.Ordinal))
            {
                user.NickName = name;
                dirty = true;
            }
            if (!string.IsNullOrWhiteSpace(name)
                && (string.IsNullOrWhiteSpace(user.UserName)
                    || !string.Equals(user.UserName, name, StringComparison.Ordinal)))
            {
                user.UserName = name;
                dirty = true;
            }
            if (!string.IsNullOrWhiteSpace(avatar)
                && !string.Equals(user.AvatarUrl, avatar, StringComparison.Ordinal))
            {
                user.AvatarUrl = avatar;
                dirty = true;
            }
            if (phoneNorm is not null
                && !string.Equals(user.Phone, phoneNorm, StringComparison.Ordinal))
            {
                await EnsurePhoneAvailableAsync(phoneNorm, user.Id, ct);
                user.Phone = phoneNorm;
                dirty = true;
            }
            if (dirty)
            {
                user.UpdatedAt = now;
                await db.Updateable(user)
                    .UpdateColumns(x => new
                    {
                        x.OpenId,
                        x.UnionId,
                        x.NickName,
                        x.UserName,
                        x.Phone,
                        x.AvatarUrl,
                        x.UpdatedAt,
                    })
                    .ExecuteCommandAsync(ct);
            }
        }

        return await IssueForUserAsync(user, ct);
    }

    private static string? NormalizePhone(string? phone)
    {
        var p = phone?.Trim() ?? "";
        if (string.IsNullOrEmpty(p)) return null;
        if (!PhoneRegex.IsMatch(p))
            throw new ArgumentException("手机号格式不正确");
        return p;
    }

    private async Task EnsurePhoneAvailableAsync(string phone, long excludeUserId, CancellationToken ct)
    {
        var q = db.Queryable<User>().Where(u => u.Phone == phone);
        if (excludeUserId > 0)
            q = q.Where(u => u.Id != excludeUserId);
        if (await q.AnyAsync(ct))
            throw new ArgumentException("该手机号已绑定其他账号");
    }


    private async Task<LoginResponse> IssueForUserAsync(User user, CancellationToken ct)
    {
        try
        {
            await officialAccountService.RefreshStatusAsync(user.Id, ct);
            var refreshed = await db.Queryable<User>().Where(u => u.Id == user.Id).Take(1).ToListAsync(ct);
            if (refreshed.Count > 0) user = refreshed[0];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "合并公众号关注状态失败 userId={UserId}", user.Id);
        }

        var studentId = await ResolveStudentIdAsync(user.Id, ct);
        var jwt = jwtOptions.Value;
        if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey 未配置或长度不足 32");

        var expires = TimeSpan.FromMinutes(jwt.ExpireMinutes <= 0 ? 10080 : jwt.ExpireMinutes);
        var token = CreateJwt(user.Id, studentId, user.OpenId, jwt, expires);

        return new LoginResponse(
            token,
            (int)expires.TotalSeconds,
            ToAuthUserDto(user, studentId));
    }

    private static string CreateJwt(
        long userId,
        long studentId,
        string openId,
        JwtOptions jwt,
        TimeSpan expires)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(AuthClaimTypes.UserId, userId.ToString()),
            new(AuthClaimTypes.StudentId, studentId.ToString()),
            new(AuthClaimTypes.OpenId, openId),
        };

        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            audience: jwt.Audience,
            claims: claims,
            expires: DateTime.UtcNow.Add(expires),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class WxSessionResponse
    {
        [JsonPropertyName("openid")]
        public string? OpenId { get; set; }

        [JsonPropertyName("session_key")]
        public string? SessionKey { get; set; }

        [JsonPropertyName("unionid")]
        public string? UnionId { get; set; }

        [JsonPropertyName("errcode")]
        public int? ErrCode { get; set; }

        [JsonPropertyName("errmsg")]
        public string? ErrMsg { get; set; }
    }

    private sealed class WxAccessTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int? ExpiresIn { get; set; }

        [JsonPropertyName("errcode")]
        public int? ErrCode { get; set; }

        [JsonPropertyName("errmsg")]
        public string? ErrMsg { get; set; }
    }

    private sealed class WxPhoneNumberResponse
    {
        [JsonPropertyName("errcode")]
        public int? ErrCode { get; set; }

        [JsonPropertyName("errmsg")]
        public string? ErrMsg { get; set; }

        [JsonPropertyName("phone_info")]
        public WxPhoneInfo? PhoneInfo { get; set; }
    }

    private sealed class WxPhoneInfo
    {
        [JsonPropertyName("phoneNumber")]
        public string? PhoneNumber { get; set; }

        [JsonPropertyName("purePhoneNumber")]
        public string? PurePhoneNumber { get; set; }

        [JsonPropertyName("countryCode")]
        public string? CountryCode { get; set; }
    }
}
