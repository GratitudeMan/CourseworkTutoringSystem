namespace HomeworkTutor.Application.Common;

/// <summary>全站繁忙（限流/队列满），应对应 HTTP 429。</summary>
public sealed class SystemBusyException : InvalidOperationException
{
    public const string ErrorCode = "SYSTEM_BUSY";

    public int? RetryAfterSeconds { get; }

    public SystemBusyException(string message, int? retryAfterSeconds = 60)
        : base(message)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}
