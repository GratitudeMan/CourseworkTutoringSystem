namespace HomeworkTutor.Application.OfficialAccount;

public record OfficialAccountStatusDto(
    bool Enabled,
    bool Followed,
    string OriginalId,
    string DisplayName,
    string QrCodeUrl,
    string GuideTitle,
    string GuideSubtitle,
    /// <summary>能否向微信主动核验关注（需公众号 AppId/Secret，且用户已有 OA OpenId）。</summary>
    bool CanAutoVerify = false,
    /// <summary>是否已生成带参专属码（失败常见原因：IP 未加公众号白名单）。</summary>
    bool BindQrReady = false);

public interface IOfficialAccountService
{
    OfficialAccountStatusDto GetPublicConfig(bool followed, bool canAutoVerify = false, bool bindQrReady = false);

    Task<OfficialAccountStatusDto> GetStatusAsync(long userId, CancellationToken ct);

    /// <summary>合并 pending，并在可核验时向微信再查一次关注状态。</summary>
    Task<OfficialAccountStatusDto> RefreshStatusAsync(long userId, CancellationToken ct);

    /// <summary>用户自证已关注（无 UnionId / 回调未到时的兜底）。</summary>
    Task<OfficialAccountStatusDto> ConfirmFollowedAsync(long userId, CancellationToken ct);

    /// <summary>用户自证已取消关注（自证关注无 OA OpenId、无法向微信核验时的兜底）。</summary>
    Task<OfficialAccountStatusDto> ConfirmUnfollowedAsync(long userId, CancellationToken ct);

    string? VerifyUrl(string signature, string timestamp, string nonce, string echostr);

    Task HandleCallbackXmlAsync(string xml, CancellationToken ct);

    /// <summary>登录后合并 pending 关注记录。</summary>
    Task TryMergePendingFollowAsync(long userId, string? unionId, CancellationToken ct);
}
