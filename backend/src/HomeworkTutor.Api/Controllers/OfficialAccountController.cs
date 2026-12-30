using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.OfficialAccount;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1")]
public class OfficialAccountController(
    IOfficialAccountService officialAccountService,
    ICurrentUser currentUser) : ControllerBase
{
    /// <summary>公众号消息服务器接入校验 + 事件推送。</summary>
    [AllowAnonymous]
    [HttpGet("wechat/official-account")]
    public IActionResult Verify(
        [FromQuery] string signature,
        [FromQuery] string timestamp,
        [FromQuery] string nonce,
        [FromQuery] string echostr)
    {
        var echo = officialAccountService.VerifyUrl(signature, timestamp, nonce, echostr);
        if (echo is null) return Unauthorized();
        return Content(echo, "text/plain");
    }

    [AllowAnonymous]
    [HttpPost("wechat/official-account")]
    public async Task<IActionResult> Callback(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var xml = await reader.ReadToEndAsync(ct);
        await officialAccountService.HandleCallbackXmlAsync(xml, ct);
        return Content("success", "text/plain");
    }

    /// <summary>当前用户是否已关注（未登录也可拿引导文案，followed=false）。</summary>
    [AllowAnonymous]
    [HttpGet("official-account/status")]
    public async Task<ActionResult<OfficialAccountStatusDto>> Status(CancellationToken ct)
    {
        if (currentUser.IsAuthenticated && currentUser.UserId > 0)
            return Ok(await officialAccountService.GetStatusAsync(currentUser.UserId, ct));
        return Ok(officialAccountService.GetPublicConfig(followed: false));
    }

    [Authorize]
    [HttpPost("official-account/refresh")]
    public async Task<ActionResult<OfficialAccountStatusDto>> Refresh(CancellationToken ct)
    {
        return Ok(await officialAccountService.RefreshStatusAsync(currentUser.UserId, ct));
    }

    /// <summary>用户确认已关注（无法自动核验时的兜底）。</summary>
    [Authorize]
    [HttpPost("official-account/confirm")]
    public async Task<ActionResult<OfficialAccountStatusDto>> Confirm(CancellationToken ct)
    {
        return Ok(await officialAccountService.ConfirmFollowedAsync(currentUser.UserId, ct));
    }

    /// <summary>用户确认已取消关注（自证关注无法向微信核验时的兜底）。</summary>
    [Authorize]
    [HttpPost("official-account/confirm-unfollow")]
    public async Task<ActionResult<OfficialAccountStatusDto>> ConfirmUnfollow(CancellationToken ct)
    {
        return Ok(await officialAccountService.ConfirmUnfollowedAsync(currentUser.UserId, ct));
    }
}
