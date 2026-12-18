using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Consultations.Entities;

public class VideoSession : BaseEntity
{
    public Guid ConsultationId { get; private set; }
    public Guid TriggeredByConsultantUserId { get; private set; }
    public VideoProviderType ProviderType { get; private set; }
    public string ExternalRoomName { get; private set; } = string.Empty;
    public VideoSessionStatus SessionStatus { get; private set; } = VideoSessionStatus.Ringing;
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? EndedAtUtc { get; private set; }
    public int? DurationSeconds { get; private set; }

    private VideoSession() { }

    public static VideoSession Create(
        Guid consultationId,
        Guid triggeredByConsultantUserId,
        VideoProviderType providerType,
        string externalRoomName)
    {
        return new VideoSession
        {
            ConsultationId = consultationId,
            TriggeredByConsultantUserId = triggeredByConsultantUserId,
            ProviderType = providerType,
            ExternalRoomName = externalRoomName
        };
    }

    public void Start()
    {
        SessionStatus = VideoSessionStatus.Active;
        StartedAtUtc = DateTimeOffset.UtcNow;
    }

    public void End()
    {
        SessionStatus = VideoSessionStatus.Ended;
        EndedAtUtc = DateTimeOffset.UtcNow;
        if (StartedAtUtc.HasValue)
            DurationSeconds = (int)(EndedAtUtc.Value - StartedAtUtc.Value).TotalSeconds;
    }

    public void MarkAsMissed() => SessionStatus = VideoSessionStatus.Missed;
}
