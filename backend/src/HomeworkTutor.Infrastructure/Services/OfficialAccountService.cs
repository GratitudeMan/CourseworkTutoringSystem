using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using HomeworkTutor.Application.OfficialAccount;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Domain;
using HomeworkTutor.Infrastructure.Auth;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace HomeworkTutor.Infrastructure.Services;

public class OfficialAccountService(
    ISqlSugarClient db,
    IHttpClientFactory httpClientFactory,
    IOptions<WeChatOfficialAccountOptions> options,
    ILogger<OfficialAccountService> logger) : IOfficialAccountService
{
    /// <summary>个人主体无 UnionId：用临时二维码 scene（htu{userId}）绑定公众号 OpenId。</summary>
    private const string BindScenePrefix = "htu";

    private static string? _cachedToken;
    private static DateTime _tokenExpireAt = DateTime.MinValue;
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static readonly ConcurrentDictionary<long, (string Url, DateTime ExpireUtc)> BindQrCache = new();

    public OfficialAccountStatusDto GetPublicConfig(bool followed, bool canAutoVerify = false, bool bindQrReady = false)
    {
        var o = options.Value;
        var enabled = o.Enabled && !string.IsNullOrWhiteSpace(o.OriginalId);
        return new OfficialAccountStatusDto(
            enabled,
            followed,
            o.OriginalId?.Trim() ?? "",
            string.IsNullOrWhiteSpace(o.DisplayName) ? "课业助手" : o.DisplayName.Trim(),
            o.QrCodeUrl?.Trim() ?? "",
            string.IsNullOrWhiteSpace(o.GuideTitle) ? "关注公众号" : o.GuideTitle.Trim(),
            string.IsNullOrWhiteSpace(o.GuideSubtitle)
                ? "关注后，作业分析进度、完成结果等会通过公众号消息提醒你；也可查看学情周报与复习要点"
                : o.GuideSubtitle.Trim(),
            canAutoVerify,
            bindQrReady);
    }

    public async Task<OfficialAccountStatusDto> GetStatusAsync(long userId, CancellationToken ct)
    {
        var followed = false;
        var canAutoVerify = false;
        if (userId > 0)
        {
            var users = await db.Queryable<User>()
                .Where(u => u.Id == userId)
                .Select(u => new { u.OfficialAccountFollowed, u.OfficialAccountOpenId })
                .Take(1)
                .ToListAsync(ct);
            if (users.Count > 0)
            {
                followed = users[0].OfficialAccountFollowed;
                canAutoVerify = CanQueryWeChat(users[0].OfficialAccountOpenId);
            }
        }

        var dto = GetPublicConfig(followed, canAutoVerify);
        // 个人主体通常无 UnionId：未关注时发带 userId 的专属码，扫码关注即可绑定 OA OpenId
        if (userId > 0 && !followed && HasOaApiCreds())
        {
            var bindQr = await GetOrCreateUserBindQrUrlAsync(userId, ct);
            if (!string.IsNullOrWhiteSpace(bindQr))
            {
                return dto with
                {
                    QrCodeUrl = bindQr,
                    BindQrReady = true,
                    GuideSubtitle =
                        "请长按下方专属二维码关注（扫本码才会绑定账号；从主页关注无法自动识别取消/刷新）",
                };
            }

            return dto with
            {
                BindQrReady = false,
                GuideSubtitle =
                    "专属二维码生成失败：请把服务器公网 IP 加入公众号后台「IP 白名单」后重试。可先点「我已关注，继续」临时进入（取消关注后需手动同步）。",
            };
        }

        return dto;
    }

    public async Task<OfficialAccountStatusDto> RefreshStatusAsync(long userId, CancellationToken ct)
    {
        var users = await db.Queryable<User>()
            .Where(u => u.Id == userId)
            .Take(1)
            .ToListAsync(ct);
        if (users.Count == 0) return GetPublicConfig(false);

        var user = users[0];
        try
        {
            await TryMergePendingFollowAsync(user.Id, user.UnionId, ct);
            // 重新加载，合并可能已改关注状态
            users = await db.Queryable<User>().Where(u => u.Id == userId).Take(1).ToListAsync(ct);
            if (users.Count == 0) return GetPublicConfig(false);
            user = users[0];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "刷新时合并 pending 关注失败 userId={UserId}", userId);
        }

        if (CanQueryWeChat(user.OfficialAccountOpenId))
        {
            try
            {
                var info = await FetchOaUserInfoAsync(user.OfficialAccountOpenId!, ct);
                if (info is not null)
                {
                    await ApplyFollowStateAsync(
                        user,
                        info.Subscribe == 1,
                        user.OfficialAccountOpenId,
                        info.UnionId,
                        ct);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "刷新公众号关注状态失败 userId={UserId}", userId);
            }
        }

        return await GetStatusAsync(userId, ct);
    }

    public async Task<OfficialAccountStatusDto> ConfirmFollowedAsync(long userId, CancellationToken ct)
    {
        var users = await db.Queryable<User>()
            .Where(u => u.Id == userId)
            .Take(1)
            .ToListAsync(ct);
        if (users.Count == 0) return GetPublicConfig(false);

        var user = users[0];
        // 先合并 pending（可能带上 OA OpenId，便于后续自动核验 / 取消关注）
        try
        {
            await TryMergePendingFollowAsync(user.Id, user.UnionId, ct);
            users = await db.Queryable<User>().Where(u => u.Id == userId).Take(1).ToListAsync(ct);
            if (users.Count == 0) return GetPublicConfig(false);
            user = users[0];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "自证关注前合并 pending 失败 userId={UserId}", userId);
        }

        // 仅在专属码可用时禁止空自证；IP 白名单未配导致拿不到 token/专属码时允许临时自证。
        if (!user.OfficialAccountFollowed)
        {
            if (string.IsNullOrWhiteSpace(user.OfficialAccountOpenId) && HasOaApiCreds())
            {
                var bindQr = await GetOrCreateUserBindQrUrlAsync(userId, ct);
                if (!string.IsNullOrWhiteSpace(bindQr))
                {
                    logger.LogInformation(
                        "拒绝自证关注：专属码可用，请扫码绑定 userId={UserId}",
                        userId);
                    return await GetStatusAsync(userId, ct);
                }
            }

            await ApplyFollowStateAsync(user, followed: true, oaOpenId: user.OfficialAccountOpenId, unionId: user.UnionId, ct);
            logger.LogInformation("用户自证已关注公众号 userId={UserId}", userId);
        }

        return await GetStatusAsync(userId, ct);
    }

    public async Task<OfficialAccountStatusDto> ConfirmUnfollowedAsync(long userId, CancellationToken ct)
    {
        var users = await db.Queryable<User>()
            .Where(u => u.Id == userId)
            .Take(1)
            .ToListAsync(ct);
        if (users.Count == 0) return GetPublicConfig(false);

        var user = users[0];
        try
        {
            await TryMergePendingFollowAsync(user.Id, user.UnionId, ct);
            users = await db.Queryable<User>().Where(u => u.Id == userId).Take(1).ToListAsync(ct);
            if (users.Count == 0) return GetPublicConfig(false);
            user = users[0];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "自证取消关注前合并 pending 失败 userId={UserId}", userId);
        }

        if (user.OfficialAccountFollowed)
        {
            // 可核验时以微信为准，避免误清
            if (CanQueryWeChat(user.OfficialAccountOpenId))
            {
                try
                {
                    var info = await FetchOaUserInfoAsync(user.OfficialAccountOpenId!, ct);
                    if (info is not null)
                    {
                        await ApplyFollowStateAsync(
                            user,
                            info.Subscribe == 1,
                            user.OfficialAccountOpenId,
                            info.UnionId,
                            ct);
                        return await GetStatusAsync(userId, ct);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "自证取消关注时核验失败 userId={UserId}", userId);
                }
            }

            await ApplyFollowStateAsync(user, followed: false, oaOpenId: user.OfficialAccountOpenId, unionId: user.UnionId, ct);
            logger.LogInformation("用户自证已取消关注公众号 userId={UserId}", userId);
        }

        return await GetStatusAsync(userId, ct);
    }

    private bool HasOaApiCreds() =>
        !string.IsNullOrWhiteSpace(options.Value.AppId)
        && !string.IsNullOrWhiteSpace(options.Value.AppSecret);

    private bool CanQueryWeChat(string? oaOpenId) =>
        !string.IsNullOrWhiteSpace(oaOpenId) && HasOaApiCreds();

    public string? VerifyUrl(string signature, string timestamp, string nonce, string echostr)
    {
        var token = options.Value.Token?.Trim() ?? "";
        if (string.IsNullOrEmpty(token)) return null;
        if (!CheckSignature(token, signature, timestamp, nonce)) return null;
        return echostr;
    }

    public async Task HandleCallbackXmlAsync(string xml, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(xml)) return;
        XDocument doc;
        try
        {
            doc = XDocument.Parse(xml);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "公众号回调 XML 解析失败");
            return;
        }

        var root = doc.Root;
        if (root is null) return;
        var msgType = (string?)root.Element("MsgType") ?? "";
        var eventName = (string?)root.Element("Event") ?? "";
        var oaOpenId = (string?)root.Element("FromUserName") ?? "";
        var eventKey = (string?)root.Element("EventKey") ?? "";
        if (!string.Equals(msgType, "event", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(oaOpenId))
            return;

        if (string.Equals(eventName, "subscribe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(eventName, "SCAN", StringComparison.OrdinalIgnoreCase))
        {
            string? unionId = null;
            try
            {
                var info = await FetchOaUserInfoAsync(oaOpenId, ct);
                unionId = info?.UnionId;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "关注/扫码事件拉取用户信息失败 openId={OpenId}", oaOpenId);
            }

            // 专属二维码 scene 优先（个人主体无 UnionId 时的绑定方式）
            if (TryParseBindUserId(eventKey, out var bindUserId))
            {
                await BindFollowToUserAsync(bindUserId, oaOpenId, unionId, followed: true, ct);
                return;
            }

            // SCAN 无 scene 绑定时忽略；subscribe 仍走 OpenId/UnionId/pending
            if (string.Equals(eventName, "subscribe", StringComparison.OrdinalIgnoreCase))
                await MarkFollowedByOaOpenIdAsync(oaOpenId, unionId, followed: true, ct);
            return;
        }

        if (string.Equals(eventName, "unsubscribe", StringComparison.OrdinalIgnoreCase))
        {
            // 取关后仍常能拉到 unionid（subscribe=0）；无 UnionId 时靠已绑定的 OfficialAccountOpenId
            string? unionId = null;
            try
            {
                var info = await FetchOaUserInfoAsync(oaOpenId, ct);
                unionId = info?.UnionId;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "取消关注事件拉取用户信息失败 openId={OpenId}", oaOpenId);
            }

            await MarkFollowedByOaOpenIdAsync(oaOpenId, unionId, followed: false, ct);
        }
    }

    private async Task BindFollowToUserAsync(
        long userId,
        string oaOpenId,
        string? unionId,
        bool followed,
        CancellationToken ct)
    {
        var users = await db.Queryable<User>().Where(u => u.Id == userId).Take(1).ToListAsync(ct);
        if (users.Count == 0)
        {
            logger.LogWarning("专属码绑定失败：用户不存在 userId={UserId} oaOpenId={OpenId}", userId, oaOpenId);
            await MarkFollowedByOaOpenIdAsync(oaOpenId, unionId, followed, ct);
            return;
        }

        await ApplyFollowStateAsync(users[0], followed, oaOpenId, unionId, ct);
        await db.Deleteable<OfficialAccountPendingFollow>()
            .Where(x => x.OfficialAccountOpenId == oaOpenId)
            .ExecuteCommandAsync(ct);
        logger.LogInformation(
            "专属二维码绑定公众号成功 userId={UserId} followed={Followed} oaOpenId={OpenId}",
            userId, followed, oaOpenId);
    }

    private static bool TryParseBindUserId(string? eventKey, out long userId)
    {
        userId = 0;
        if (string.IsNullOrWhiteSpace(eventKey)) return false;
        var key = eventKey.Trim();
        const string qrscene = "qrscene_";
        if (key.StartsWith(qrscene, StringComparison.OrdinalIgnoreCase))
            key = key[qrscene.Length..];
        if (!key.StartsWith(BindScenePrefix, StringComparison.OrdinalIgnoreCase))
            return false;
        return long.TryParse(key[BindScenePrefix.Length..], out userId) && userId > 0;
    }

    private async Task<string?> GetOrCreateUserBindQrUrlAsync(long userId, CancellationToken ct)
    {
        if (BindQrCache.TryGetValue(userId, out var cached) && DateTime.UtcNow < cached.ExpireUtc)
            return cached.Url;

        var token = await GetAccessTokenAsync(ct);
        if (string.IsNullOrEmpty(token)) return null;

        var scene = $"{BindScenePrefix}{userId}";
        var payload = JsonSerializer.Serialize(new
        {
            expire_seconds = 2592000,
            action_name = "QR_STR_SCENE",
            action_info = new { scene = new { scene_str = scene } },
        });

        try
        {
            var client = httpClientFactory.CreateClient();
            var url =
                $"https://api.weixin.qq.com/cgi-bin/qrcode/create?access_token={Uri.EscapeDataString(token)}";
            using var resp = await client.PostAsync(
                url,
                new StringContent(payload, Encoding.UTF8, "application/json"),
                ct);
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("ticket", out var ticketEl))
            {
                logger.LogWarning("创建公众号绑定二维码失败 userId={UserId}: {Json}", userId, json);
                return null;
            }

            var ticket = ticketEl.GetString();
            if (string.IsNullOrWhiteSpace(ticket)) return null;

            var qrUrl =
                $"https://mp.weixin.qq.com/cgi-bin/showqrcode?ticket={Uri.EscapeDataString(ticket)}";
            var expireSeconds = doc.RootElement.TryGetProperty("expire_seconds", out var expEl)
                ? expEl.GetInt32()
                : 2592000;
            // 提前半天过期，避免边界失效
            var expireAt = DateTime.UtcNow.AddSeconds(Math.Max(3600, expireSeconds - 12 * 3600));
            BindQrCache[userId] = (qrUrl, expireAt);
            return qrUrl;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "创建公众号绑定二维码异常 userId={UserId}", userId);
            return null;
        }
    }

    private async Task MarkFollowedByOaOpenIdAsync(
        string oaOpenId,
        string? unionId,
        bool followed,
        CancellationToken ct)
    {
        User? user = null;
        var byOa = await db.Queryable<User>()
            .Where(u => u.OfficialAccountOpenId == oaOpenId)
            .Take(1)
            .ToListAsync(ct);
        if (byOa.Count > 0) user = byOa[0];

        if (user is null && !string.IsNullOrWhiteSpace(unionId))
        {
            var byUnion = await db.Queryable<User>()
                .Where(u => u.UnionId == unionId)
                .Take(1)
                .ToListAsync(ct);
            if (byUnion.Count > 0) user = byUnion[0];
        }

        if (user is null)
        {
            logger.LogInformation(
                "公众号关注事件暂无对应用户，写入 pending oaOpenId={OpenId} unionId={UnionId} followed={Followed}",
                oaOpenId, unionId, followed);
            var pending = new OfficialAccountPendingFollow
            {
                OfficialAccountOpenId = oaOpenId.Trim(),
                UnionId = string.IsNullOrWhiteSpace(unionId) ? null : unionId.Trim(),
                Followed = followed,
                UpdatedAt = AppClock.ChinaNow,
            };
            var exists = await db.Queryable<OfficialAccountPendingFollow>()
                .Where(x => x.OfficialAccountOpenId == pending.OfficialAccountOpenId)
                .AnyAsync(ct);
            if (exists)
                await db.Updateable(pending).ExecuteCommandAsync(ct);
            else
                await db.Insertable(pending).ExecuteCommandAsync(ct);
            return;
        }

        await ApplyFollowStateAsync(user, followed, oaOpenId, unionId, ct);
        await db.Deleteable<OfficialAccountPendingFollow>()
            .Where(x => x.OfficialAccountOpenId == oaOpenId)
            .ExecuteCommandAsync(ct);
    }

    /// <summary>微信登录后：用 UnionId / 已有 OA OpenId 合并 pending 关注状态。</summary>
    public async Task TryMergePendingFollowAsync(long userId, string? unionId, CancellationToken ct)
    {
        var users = await db.Queryable<User>().Where(u => u.Id == userId).Take(1).ToListAsync(ct);
        if (users.Count == 0) return;
        var user = users[0];

        OfficialAccountPendingFollow? pending = null;
        if (!string.IsNullOrWhiteSpace(user.OfficialAccountOpenId))
        {
            var list = await db.Queryable<OfficialAccountPendingFollow>()
                .Where(x => x.OfficialAccountOpenId == user.OfficialAccountOpenId)
                .Take(1)
                .ToListAsync(ct);
            if (list.Count > 0) pending = list[0];
        }
        if (pending is null && !string.IsNullOrWhiteSpace(unionId))
        {
            var list = await db.Queryable<OfficialAccountPendingFollow>()
                .Where(x => x.UnionId == unionId)
                .OrderBy(x => x.UpdatedAt, OrderByType.Desc)
                .Take(1)
                .ToListAsync(ct);
            if (list.Count > 0) pending = list[0];
        }
        if (pending is null) return;

        await ApplyFollowStateAsync(user, pending.Followed, pending.OfficialAccountOpenId, pending.UnionId, ct);
        await db.Deleteable<OfficialAccountPendingFollow>()
            .Where(x => x.OfficialAccountOpenId == pending.OfficialAccountOpenId)
            .ExecuteCommandAsync(ct);
    }

    private async Task ApplyFollowStateAsync(
        User user,
        bool followed,
        string? oaOpenId,
        string? unionId,
        CancellationToken ct)
    {
        user.OfficialAccountFollowed = followed;
        user.OfficialAccountFollowedAt = followed ? AppClock.ChinaNow : user.OfficialAccountFollowedAt;
        if (!string.IsNullOrWhiteSpace(oaOpenId))
            user.OfficialAccountOpenId = oaOpenId.Trim();
        if (!string.IsNullOrWhiteSpace(unionId) && string.IsNullOrWhiteSpace(user.UnionId))
            user.UnionId = unionId.Trim();
        user.UpdatedAt = AppClock.ChinaNow;

        await db.Updateable(user)
            .UpdateColumns(x => new
            {
                x.OfficialAccountFollowed,
                x.OfficialAccountFollowedAt,
                x.OfficialAccountOpenId,
                x.UnionId,
                x.UpdatedAt
            })
            .ExecuteCommandAsync(ct);

        logger.LogInformation(
            "公众号关注状态已更新 userId={UserId} followed={Followed}",
            user.Id, followed);
    }

    private async Task<OaUserInfo?> FetchOaUserInfoAsync(string oaOpenId, CancellationToken ct)
    {
        var token = await GetAccessTokenAsync(ct);
        if (string.IsNullOrEmpty(token)) return null;

        var client = httpClientFactory.CreateClient();
        var url =
            $"https://api.weixin.qq.com/cgi-bin/user/info?access_token={Uri.EscapeDataString(token)}&openid={Uri.EscapeDataString(oaOpenId)}&lang=zh_CN";
        using var resp = await client.GetAsync(url, ct);
        var json = await resp.Content.ReadAsStringAsync(ct);
        var info = JsonSerializer.Deserialize<OaUserInfo>(json);
        if (info?.ErrCode is > 0)
        {
            logger.LogWarning("公众号 user/info 失败: {Json}", json);
            return null;
        }
        return info;
    }

    private async Task<string?> GetAccessTokenAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.AppId) || string.IsNullOrWhiteSpace(o.AppSecret))
            return null;

        await TokenLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow < _tokenExpireAt)
                return _cachedToken;

            var client = httpClientFactory.CreateClient();
            var url =
                $"https://api.weixin.qq.com/cgi-bin/token?grant_type=client_credential&appid={Uri.EscapeDataString(o.AppId.Trim())}&secret={Uri.EscapeDataString(o.AppSecret.Trim())}";
            using var resp = await client.GetAsync(url, ct);
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("access_token", out var tokenEl))
            {
                logger.LogWarning("获取公众号 access_token 失败: {Json}", json);
                return null;
            }
            _cachedToken = tokenEl.GetString();
            var expires = doc.RootElement.TryGetProperty("expires_in", out var expEl)
                ? expEl.GetInt32()
                : 7200;
            _tokenExpireAt = DateTime.UtcNow.AddSeconds(Math.Max(60, expires - 120));
            return _cachedToken;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private static bool CheckSignature(string token, string signature, string timestamp, string nonce)
    {
        var arr = new[] { token, timestamp, nonce };
        Array.Sort(arr, StringComparer.Ordinal);
        var raw = string.Concat(arr);
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(raw));
        var sb = new StringBuilder(hash.Length * 2);
        foreach (var b in hash) sb.Append(b.ToString("x2"));
        return string.Equals(sb.ToString(), signature, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class OaUserInfo
    {
        [JsonPropertyName("subscribe")]
        public int Subscribe { get; set; }

        [JsonPropertyName("openid")]
        public string? OpenId { get; set; }

        [JsonPropertyName("unionid")]
        public string? UnionId { get; set; }

        [JsonPropertyName("errcode")]
        public int? ErrCode { get; set; }
    }
}
