using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

public class Notification : BaseEntity
{
    public Guid RecipientUserId { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public string? MetadataJson { get; private set; }
    public bool IsRead { get; private set; }
    public DateTimeOffset? ReadAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private Notification() { }

    public static Notification Create(
        Guid recipientUserId,
        string type,
        string title,
        string message,
        string? metadataJson = null)
    {
        var now = DateTimeOffset.UtcNow;
        return new Notification
        {
            RecipientUserId = recipientUserId,
            Type = type,
            Title = title,
            Message = message,
            MetadataJson = metadataJson,
            IsRead = false,
            CreatedAtUtc = now,
            CreatedAt = now
        };
    }

    public void MarkAsRead()
    {
        if (IsRead)
            return;

        IsRead = true;
        ReadAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
