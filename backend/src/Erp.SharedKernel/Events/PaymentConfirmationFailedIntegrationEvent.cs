using MediatR;

namespace Erp.SharedKernel.Events;

public sealed record PaymentConfirmationFailedIntegrationEvent(
    Guid PaymentId,
    string ModuleName,
    Guid ReferenceEntityId,
    string FailureReason,
    DateTimeOffset OccurredAtUtc) : INotification;
