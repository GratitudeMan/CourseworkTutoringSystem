using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace HomeworkTutor.Infrastructure.Auth;

public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string plainBody, CancellationToken ct);
}

/// <summary>基于 MailKit 的 SMTP 发信（正确支持新浪 465 隐式 SSL）。</summary>
public class SmtpEmailSender(
    IOptions<SmtpOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string toEmail, string subject, string plainBody, CancellationToken ct)
    {
        var cfg = options.Value;
        if (!cfg.Enabled)
            throw new InvalidOperationException("SMTP 未启用");
        if (string.IsNullOrWhiteSpace(cfg.Host))
            throw new InvalidOperationException("Smtp:Host 未配置");
        if (string.IsNullOrWhiteSpace(cfg.UserName) || string.IsNullOrWhiteSpace(cfg.Password))
            throw new InvalidOperationException("Smtp:UserName / Password 未配置");

        var fromAddress = string.IsNullOrWhiteSpace(cfg.FromAddress) ? cfg.UserName.Trim() : cfg.FromAddress.Trim();
        var fromName = string.IsNullOrWhiteSpace(cfg.FromName) ? fromAddress : cfg.FromName.Trim();

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName, fromAddress));
        message.To.Add(MailboxAddress.Parse(toEmail.Trim()));
        message.Subject = subject;
        message.Body = new TextPart("plain")
        {
            Text = plainBody
        };

        var portsToTry = DistinctPorts(cfg.Port, 465, 587);
        Exception? last = null;
        foreach (var port in portsToTry)
        {
            try
            {
                await SendOnceAsync(cfg, message, port, ct);
                logger.LogInformation("SMTP mail sent to {To} via {Host}:{Port}", toEmail, cfg.Host, port);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                last = ex;
                logger.LogWarning(ex, "SMTP attempt failed {Host}:{Port}", cfg.Host, port);
            }
        }

        var detail = Describe(last);
        throw new InvalidOperationException($"邮件发送失败：{detail}");
    }

    private static async Task SendOnceAsync(SmtpOptions cfg, MimeMessage message, int port, CancellationToken ct)
    {
        using var client = new SmtpClient();
        client.Timeout = 25_000;
        var socketOptions = port switch
        {
            465 => SecureSocketOptions.SslOnConnect,
            587 => SecureSocketOptions.StartTls,
            _ => cfg.EnableSsl ? SecureSocketOptions.StartTlsWhenAvailable : SecureSocketOptions.Auto
        };

        await client.ConnectAsync(cfg.Host.Trim(), port, socketOptions, ct);
        try
        {
            await client.AuthenticateAsync(cfg.UserName.Trim(), cfg.Password, ct);
            await client.SendAsync(message, ct);
        }
        finally
        {
            if (client.IsConnected)
                await client.DisconnectAsync(true, ct);
        }
    }

    private static int[] DistinctPorts(params int[] ports) =>
        ports.Where(p => p > 0).Distinct().ToArray();

    private static string Describe(Exception? ex)
    {
        if (ex is null) return "未知错误";
        var msg = ex.Message;
        if (ex.InnerException is not null)
            msg += "；" + ex.InnerException.Message;
        // 常见提示
        if (msg.Contains("Authentication", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("535", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("534", StringComparison.OrdinalIgnoreCase))
        {
            return msg + "（请确认新浪邮箱已开启 SMTP，且密码为客户端授权码而非网页登录密码）";
        }
        return msg;
    }
}
