using MediatR;

namespace Erp.SharedKernel.Events;

public sealed record SubscriptionStatusChangedIntegrationEvent(
    Guid RecipientUserId,
    string TargetType,
    Guid TargetId,
    string NewStatus,
    DateTimeOffset? ExpiresAtUtc,
    string? Reason,
    DateTimeOffset OccurredAtUtc) : INotification;
