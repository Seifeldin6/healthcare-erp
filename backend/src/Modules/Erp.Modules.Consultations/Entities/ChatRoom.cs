using Erp.SharedKernel.Entities;

namespace Erp.Modules.Consultations.Entities;

public class ChatRoom : BaseEntity
{
    public Guid ConsultationId { get; private set; }
    public bool IsReadOnly { get; private set; }
    public DateTimeOffset OpenedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ClosedAtUtc { get; private set; }

    private ChatRoom() { }

    public static ChatRoom Create(Guid consultationId)
    {
        return new ChatRoom { ConsultationId = consultationId };
    }

    public void Close()
    {
        IsReadOnly = true;
        ClosedAtUtc = DateTimeOffset.UtcNow;
    }
}
