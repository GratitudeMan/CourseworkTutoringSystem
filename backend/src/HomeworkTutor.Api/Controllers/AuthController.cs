using HomeworkTutor.Application.Auth;
using HomeworkTutor.Infrastructure.Analysis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(
    IAuthService authService,
    ICurrentUser currentUser,
    ILocalHomeworkImageStore imageStore) : ControllerBase
{
    public record DevLoginRequest(string? OpenId);
    public record WeChatLoginRequest(
        string Code,
        string? PhoneCode = null,
        string? NickName = null,
        string? AvatarUrl = null,
        string? Phone = null);
    public record UpdateAccountRequest(string? Phone = null, string? UserName = null);
    public record PasswordLoginRequest(string UserName, string Password, string CaptchaId, string CaptchaCode);
    public record SetPasswordRequest(string Password);
    public record SendSmsRequest(string Phone);
    public record PhoneLoginRequest(string Phone, string SmsCode);
    public record SendEmailRequest(string Email);
    public record EmailLoginRequest(string Email, string EmailCode);
    public record AvatarUploadResponse(string Url);

    [AllowAnonymous]
    [HttpGet("captcha")]
    [ProducesResponseType(typeof(CaptchaResponse), StatusCodes.Status200OK)]
    public ActionResult<CaptchaResponse> Captcha() => Ok(authService.CreateCaptcha());

    [AllowAnonymous]
    [HttpPost("dev/login")]
    public async Task<ActionResult<LoginResponse>> DevLogin(
        [FromBody] DevLoginRequest? request,
        CancellationToken ct)
    {
        try
        {
            return Ok(await authService.DevLoginAsync(request?.OpenId, ct));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// 微信 chooseAvatar 得到的是本地临时路径，登录前需上传后才能持久化展示。
    /// </summary>
    [AllowAnonymous]
    [HttpPost("avatar")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(AvatarUploadResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AvatarUploadResponse>> UploadAvatar(
        IFormFile file,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest("请选择头像文件");

        var name = string.IsNullOrWhiteSpace(file.FileName) ? "avatar.jpg" : file.FileName;
        var ext = Path.GetExtension(name);
        if (string.IsNullOrWhiteSpace(ext))
        {
            name += ".jpg";
            ext = ".jpg";
        }

        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".gif"
        };
        if (!allowed.Contains(ext))
            return BadRequest("头像仅支持 jpg/png/webp/gif");

        try
        {
            await using var stream = file.OpenReadStream();
            // studentId=0：公共头像目录
            var stored = await imageStore.SaveAsync(
                stream,
                name,
                string.IsNullOrWhiteSpace(file.ContentType) ? "image/jpeg" : file.ContentType,
                studentId: 0,
                ct);
            var prefix = imageStore.GetPublicUrlPrefix();
            var url = $"{Request.Scheme}://{Request.Host}{prefix}/{stored.OssKey}";
            return Ok(new AvatarUploadResponse(url));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [AllowAnonymous]
    [HttpPost("wechat/login")]
    public async Task<ActionResult<LoginResponse>> WeChatLogin(
        [FromBody] WeChatLoginRequest request,
        CancellationToken ct)
    {
        try
        {
            return Ok(await authService.WeChatLoginAsync(
                request.Code,
                request.PhoneCode,
                request.NickName,
                request.AvatarUrl,
                request.Phone,
                ct));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(ex.Message);
        }
    }

    [AllowAnonymous]
    [HttpPost("password/login")]
    public async Task<ActionResult<LoginResponse>> PasswordLogin(
        [FromBody] PasswordLoginRequest request,
        CancellationToken ct)
    {
        try
        {
            return Ok(await authService.PasswordLoginAsync(
                request.UserName, request.Password, request.CaptchaId, request.CaptchaCode, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (ex.Message.Contains("Invalid column", StringComparison.OrdinalIgnoreCase)
                                   || ex.Message.Contains("Invalid column name", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("请先执行 database/007_user_login_fields.sql");
        }
    }

    /// <summary>首次设置登录密码（绑定手机后引导）。</summary>
    [HttpPost("password/set")]
    [ProducesResponseType(typeof(AuthUserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthUserDto>> SetPassword(
        [FromBody] SetPasswordRequest request,
        CancellationToken ct)
    {
        try
        {
            return Ok(await authService.SetPasswordAsync(currentUser.UserId, request.Password, ct));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(ex.Message);
        }
    }

    [AllowAnonymous]
    [HttpPost("sms/send")]
    public async Task<ActionResult> SendSms([FromBody] SendSmsRequest request, CancellationToken ct)
    {
        try
        {
            await authService.SendSmsCodeAsync(request.Phone, ct);
            return Ok(new { message = "验证码已发送（开发环境固定 123456）" });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            // 同号限频等
            return BadRequest(ex.Message);
        }
    }

    [AllowAnonymous]
    [HttpPost("phone/login")]
    public async Task<ActionResult<LoginResponse>> PhoneLogin(
        [FromBody] PhoneLoginRequest request,
        CancellationToken ct)
    {
        try
        {
            return Ok(await authService.PhoneLoginAsync(request.Phone, request.SmsCode, ct));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(ex.Message);
        }
    }

    [AllowAnonymous]
    [HttpPost("email/send")]
    public async Task<ActionResult> SendEmail([FromBody] SendEmailRequest request, CancellationToken ct)
    {
        try
        {
            await authService.SendEmailCodeAsync(request.Email, ct);
            return Ok(new { message = "验证码已发送，请查收邮箱" });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [AllowAnonymous]
    [HttpPost("email/login")]
    public async Task<ActionResult<LoginResponse>> EmailLogin(
        [FromBody] EmailLoginRequest request,
        CancellationToken ct)
    {
        try
        {
            return Ok(await authService.EmailLoginAsync(request.Email, request.EmailCode, ct));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>刷新 JWT（建档后更新 student_id）。</summary>
    [HttpPost("refresh")]
    public async Task<ActionResult<LoginResponse>> Refresh(CancellationToken ct)
    {
        try
        {
            return Ok(await authService.RefreshAsync(currentUser.UserId, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthUserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken ct)
    {
        try
        {
            return Ok(await authService.GetMeAsync(currentUser.UserId, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>保存手机号 / 用户名到 Users 表。</summary>
    [HttpPut("me/account")]
    [ProducesResponseType(typeof(AuthUserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthUserDto>> UpdateAccount(
        [FromBody] UpdateAccountRequest request,
        CancellationToken ct)
    {
        try
        {
            return Ok(await authService.UpdateAccountAsync(
                currentUser.UserId,
                request.Phone,
                request.UserName,
                ct));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(ex.Message);
        }
    }
}
