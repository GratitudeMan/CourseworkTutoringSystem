using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace HomeworkTutor.Infrastructure.Auth;

public interface ICaptchaStore
{
    (string Id, string Code) Create(TimeSpan ttl);
    bool ValidateAndConsume(string id, string code);
}

public interface ISmsCodeStore
{
    /// <summary>
    /// 签发验证码。同号限频失败时抛出 <see cref="InvalidOperationException"/>。
    /// </summary>
    string Issue(string phone, TimeSpan ttl);

    bool ValidateAndConsume(string phone, string code);
}

public interface IEmailCodeStore
{
    /// <param name="fixedDevCode">为 true 时固定签发 123456（SMTP 未启用时）。</param>
    string Issue(string email, TimeSpan ttl, bool fixedDevCode = false);
    bool ValidateAndConsume(string email, string code);
    /// <summary>发信失败时回滚，避免限频占坑。</summary>
    void UndoIssue(string email);
}

public class CaptchaStore : ICaptchaStore
{
    private readonly ConcurrentDictionary<string, (string Code, DateTime Exp)> _map = new();

    public (string Id, string Code) Create(TimeSpan ttl)
    {
        Cleanup();
        var id = Guid.NewGuid().ToString("N");
        var code = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4");
        _map[id] = (code, DateTime.UtcNow.Add(ttl));
        return (id, code);
    }

    public bool ValidateAndConsume(string id, string code)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(code))
            return false;
        if (!_map.TryRemove(id.Trim(), out var entry))
            return false;
        if (DateTime.UtcNow > entry.Exp)
            return false;
        return string.Equals(entry.Code, code.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private void Cleanup()
    {
        var now = DateTime.UtcNow;
        foreach (var kv in _map)
        {
            if (now > kv.Value.Exp)
                _map.TryRemove(kv.Key, out _);
        }
    }
}

public class SmsCodeStore : ISmsCodeStore
{
    /// <summary>同一手机号两次发送最小间隔。</summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(60);

    /// <summary>同一手机号自然日（UTC+8）内最多发送次数。</summary>
    public const int MaxSendsPerDay = 10;

    private readonly ConcurrentDictionary<string, (string Code, DateTime Exp)> _codes = new();
    private readonly ConcurrentDictionary<string, PhoneSendState> _rate = new();
    private readonly object _gate = new();

    public string Issue(string phone, TimeSpan ttl)
    {
        var normalized = Normalize(phone);
        var now = DateTime.UtcNow;
        var dayKey = DayKeyChina(now);

        lock (_gate)
        {
            CleanupRate(now);

            var state = _rate.GetOrAdd(normalized, _ => new PhoneSendState());
            if (state.DayKey != dayKey)
            {
                state.DayKey = dayKey;
                state.DayCount = 0;
            }

            if (state.LastSentAt is { } last)
            {
                var wait = MinInterval - (now - last);
                if (wait > TimeSpan.Zero)
                {
                    var sec = (int)Math.Ceiling(wait.TotalSeconds);
                    throw new InvalidOperationException($"发送过于频繁，请 {sec} 秒后再试");
                }
            }

            if (state.DayCount >= MaxSendsPerDay)
                throw new InvalidOperationException($"今日发送次数已达上限（{MaxSendsPerDay} 次），请明天再试");

            // MVP mock：固定便于联调；生产对接短信后改为随机
            var code = "123456";
            _codes[normalized] = (code, now.Add(ttl));
            state.LastSentAt = now;
            state.DayCount += 1;
            _rate[normalized] = state;
            return code;
        }
    }

    public bool ValidateAndConsume(string phone, string code)
    {
        var normalized = Normalize(phone);
        if (!_codes.TryRemove(normalized, out var entry))
            return false;
        if (DateTime.UtcNow > entry.Exp)
            return false;
        return string.Equals(entry.Code, code.Trim(), StringComparison.Ordinal);
    }

    private void CleanupRate(DateTime nowUtc)
    {
        // 清理超过 2 天未活跃的限频记录，避免字典无限增长
        var staleBefore = nowUtc.AddDays(-2);
        foreach (var kv in _rate)
        {
            if (kv.Value.LastSentAt is null || kv.Value.LastSentAt < staleBefore)
                _rate.TryRemove(kv.Key, out _);
        }
    }

    private static string DayKeyChina(DateTime utcNow)
        => utcNow.AddHours(8).ToString("yyyy-MM-dd");

    private static string Normalize(string phone) => phone.Trim();

    private sealed class PhoneSendState
    {
        public DateTime? LastSentAt { get; set; }
        public string DayKey { get; set; } = "";
        public int DayCount { get; set; }
    }
}

public class EmailCodeStore : IEmailCodeStore
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(60);
    public const int MaxSendsPerDay = 10;

    private readonly ConcurrentDictionary<string, (string Code, DateTime Exp)> _codes = new();
    private readonly ConcurrentDictionary<string, EmailSendState> _rate = new();
    private readonly object _gate = new();

    public string Issue(string email, TimeSpan ttl, bool fixedDevCode = false)
    {
        var normalized = Normalize(email);
        var now = DateTime.UtcNow;
        var dayKey = DayKeyChina(now);

        lock (_gate)
        {
            CleanupRate(now);

            var state = _rate.GetOrAdd(normalized, _ => new EmailSendState());
            if (state.DayKey != dayKey)
            {
                state.DayKey = dayKey;
                state.DayCount = 0;
            }

            if (state.LastSentAt is { } last)
            {
                var wait = MinInterval - (now - last);
                if (wait > TimeSpan.Zero)
                {
                    var sec = (int)Math.Ceiling(wait.TotalSeconds);
                    throw new InvalidOperationException($"发送过于频繁，请 {sec} 秒后再试");
                }
            }

            if (state.DayCount >= MaxSendsPerDay)
                throw new InvalidOperationException($"今日发送次数已达上限（{MaxSendsPerDay} 次），请明天再试");

            var code = fixedDevCode
                ? "123456"
                : RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            _codes[normalized] = (code, now.Add(ttl));
            state.LastSentAt = now;
            state.DayCount += 1;
            _rate[normalized] = state;
            return code;
        }
    }

    public bool ValidateAndConsume(string email, string code)
    {
        var normalized = Normalize(email);
        if (!_codes.TryRemove(normalized, out var entry))
            return false;
        if (DateTime.UtcNow > entry.Exp)
            return false;
        return string.Equals(entry.Code, code.Trim(), StringComparison.Ordinal);
    }

    public void UndoIssue(string email)
    {
        var normalized = Normalize(email);
        lock (_gate)
        {
            _codes.TryRemove(normalized, out _);
            if (_rate.TryGetValue(normalized, out var state))
            {
                state.DayCount = Math.Max(0, state.DayCount - 1);
                state.LastSentAt = null;
                _rate[normalized] = state;
            }
        }
    }

    private void CleanupRate(DateTime nowUtc)
    {
        var staleBefore = nowUtc.AddDays(-2);
        foreach (var kv in _rate)
        {
            if (kv.Value.LastSentAt is null || kv.Value.LastSentAt < staleBefore)
                _rate.TryRemove(kv.Key, out _);
        }
    }

    private static string DayKeyChina(DateTime utcNow)
        => utcNow.AddHours(8).ToString("yyyy-MM-dd");

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();

    private sealed class EmailSendState
    {
        public DateTime? LastSentAt { get; set; }
        public string DayKey { get; set; } = "";
        public int DayCount { get; set; }
    }
}

public static class PasswordHasher
{
    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            100_000,
            HashAlgorithmName.SHA256,
            32);
        return $"pbkdf2${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return false;
        var parts = stored.Split('$');
        if (parts.Length != 3 || parts[0] != "pbkdf2") return false;
        var salt = Convert.FromBase64String(parts[1]);
        var expect = Convert.FromBase64String(parts[2]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            100_000,
            HashAlgorithmName.SHA256,
            32);
        return CryptographicOperations.FixedTimeEquals(actual, expect);
    }
}

public static class CaptchaImage
{
    /// <summary>简易 SVG 验证码（无需图形库）。</summary>
    public static string ToSvgDataUrl(string code)
    {
        var sb = new StringBuilder();
        sb.Append("<svg xmlns='http://www.w3.org/2000/svg' width='120' height='40'>");
        sb.Append("<rect width='100%' height='100%' fill='#f1f5f9'/>");
        var rnd = Random.Shared;
        for (var i = 0; i < 4; i++)
        {
            var x1 = rnd.Next(0, 120);
            var y1 = rnd.Next(0, 40);
            var x2 = rnd.Next(0, 120);
            var y2 = rnd.Next(0, 40);
            sb.Append($"<line x1='{x1}' y1='{y1}' x2='{x2}' y2='{y2}' stroke='#cbd5e1' stroke-width='1'/>");
        }
        sb.Append("<text x='50%' y='55%' dominant-baseline='middle' text-anchor='middle' ");
        sb.Append("font-family='Arial,sans-serif' font-size='22' font-weight='700' fill='#2563eb' ");
        sb.Append($"letter-spacing='6'>{System.Security.SecurityElement.Escape(code)}</text>");
        sb.Append("</svg>");
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        return "data:image/svg+xml;base64," + b64;
    }
}
