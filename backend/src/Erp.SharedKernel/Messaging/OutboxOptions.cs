namespace Erp.SharedKernel.Messaging;

public sealed class OutboxOptions
{
    public int MaxAttempts { get; set; } = 8;
    public int BaseRetryDelaySeconds { get; set; } = 5;
    public int MaxRetryDelaySeconds { get; set; } = 3600;
    public int LeaseSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 50;
    public int PollIntervalMilliseconds { get; set; } = 2000;
    public bool BackgroundDispatchEnabled { get; set; } = true;

    // Exponential backoff: base, 2x base, 4x base, ... capped.
    public TimeSpan RetryDelay(int attempts)
    {
        var seconds = BaseRetryDelaySeconds * Math.Pow(2, Math.Max(0, attempts - 1));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxRetryDelaySeconds));
    }
}
