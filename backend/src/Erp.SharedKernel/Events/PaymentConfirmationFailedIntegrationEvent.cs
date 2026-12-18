using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record PaymentConfirmationFailedIntegrationEvent(
    Guid PaymentId,
    string ModuleName,
    Guid ReferenceEntityId,
    string FailureReason,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
