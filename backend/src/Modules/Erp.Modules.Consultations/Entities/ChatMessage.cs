using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Consultations.Entities;

// Part of the medical record: content and attachment never change after sending; only the delivery and read receipts
// of the other participant are recorded.
public class ChatMessage : BaseEntity
{
    public Guid ChatRoomId { get; private set; }
    public Guid SenderUserId { get; private set; }
    public ChatSenderRole SenderRole { get; private set; }
    public ChatMessageType MessageType { get; private set; }
    public string? MessageContent { get; private set; }
    public string? AttachmentUrl { get; private set; }
    public Guid? AttachmentFileId { get; private set; }
    public bool IsRead { get; private set; }
    public DateTimeOffset SentAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeliveredAtUtc { get; private set; }
    public DateTimeOffset? ReadAtUtc { get; private set; }

    private ChatMessage() { }

    public static ChatMessage Create(
        Guid chatRoomId,
        Guid senderUserId,
        ChatSenderRole senderRole,
        ChatMessageType messageType,
        string? messageContent,
        string? attachmentUrl,
        Guid? attachmentFileId = null,
        Guid? id = null)
    {
        var message = new ChatMessage
        {
            ChatRoomId = chatRoomId,
            SenderUserId = senderUserId,
            SenderRole = senderRole,
            MessageType = messageType,
            MessageContent = messageContent,
            AttachmentUrl = attachmentUrl,
            AttachmentFileId = attachmentFileId
        };
        if (id.HasValue)
            message.Id = id.Value;
        return message;
    }

    public string Status => ReadAtUtc.HasValue || IsRead ? "Read" : DeliveredAtUtc.HasValue ? "Delivered" : "Sent";

    public void MarkAsRead()
    {
        var now = DateTimeOffset.UtcNow;
        IsRead = true;
        ReadAtUtc ??= now;
        DeliveredAtUtc ??= now;
    }
}
