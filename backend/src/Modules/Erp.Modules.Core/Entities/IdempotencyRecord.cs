namespace Erp.Modules.Core.Entities;

public enum IdempotencyRecordStatus
{
    InProgress,
    Completed
}

// The stored result of one idempotent request, kept for Idempotency:RetentionHours and then purged.
public class IdempotencyRecord
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public string RequestFingerprint { get; private set; } = string.Empty;
    public string Method { get; private set; } = string.Empty;
    public string Path { get; private set; } = string.Empty;
    public IdempotencyRecordStatus Status { get; private set; }
    public int? ResponseStatusCode { get; private set; }
    public string? ResponseContentType { get; private set; }
    public string? ResponseLocation { get; private set; }
    public byte[]? ResponseBody { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset LockedUntilUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }

    private IdempotencyRecord() { }
}
