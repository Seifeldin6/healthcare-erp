namespace Erp.SharedKernel.Messaging;

public enum OutboxMessageStatus
{
    Pending,
    Processing,
    Processed,
    DeadLettered
}

// An integration event stored in the same transaction as the state change that raised it.
public sealed class OutboxMessage
{
    public Guid Id { get; private set; }
    public long Sequence { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public OutboxMessageStatus Status { get; private set; } = OutboxMessageStatus.Pending;
    public int Attempts { get; private set; }
    public DateTimeOffset NextAttemptAtUtc { get; private set; }
    public DateTimeOffset? LockedUntilUtc { get; private set; }

    // The claim that holds the lease; only that claim may renew the lease or record the outcome.
    public Guid? LockedBy { get; private set; }
    public DateTimeOffset? ProcessedAtUtc { get; private set; }
    public DateTimeOffset? DeadLetteredAtUtc { get; private set; }
    public string? LastError { get; private set; }

    private OutboxMessage() { }

    internal static OutboxMessage Create(Guid id, string eventType, string payload, DateTimeOffset occurredAtUtc)
        => new()
        {
            Id = id,
            EventType = eventType,
            Payload = payload,
            OccurredAtUtc = occurredAtUtc,
            NextAttemptAtUtc = occurredAtUtc
        };
}

public sealed class InboxMessage
{
    public Guid EventId { get; private set; }
    public string Handler { get; private set; } = string.Empty;
    public DateTimeOffset ProcessedAtUtc { get; private set; }

    private InboxMessage() { }
}
