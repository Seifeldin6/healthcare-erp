namespace Erp.SharedKernel.Messaging;

public sealed class OutboxOptions
{
    public int MaxAttempts { get; set; } = 8;
    public int BaseRetryDelaySeconds { get; set; } = 5;
    public int MaxRetryDelaySeconds { get; set; } = 3600;

    // The lease covers one message: it is renewed right before each message of a claimed batch is handled.
    public int LeaseSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 50;
    public int PollIntervalMilliseconds { get; set; } = 2000;
    public bool BackgroundDispatchEnabled { get; set; } = true;

    // Processed outbox messages and inbox records are deleted after these periods; dead letters stay until resolved.
    public int ProcessedRetentionDays { get; set; } = 7;
    public int InboxRetentionDays { get; set; } = 30;
    public int RetentionBatchSize { get; set; } = 1000;
    public int RetentionIntervalMinutes { get; set; } = 60;
    public bool RetentionEnabled { get; set; } = true;

    // Exponential backoff: base, 2x base, 4x base, ... capped.
    public TimeSpan RetryDelay(int attempts)
    {
        var seconds = BaseRetryDelaySeconds * Math.Pow(2, Math.Max(0, attempts - 1));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxRetryDelaySeconds));
    }
}
