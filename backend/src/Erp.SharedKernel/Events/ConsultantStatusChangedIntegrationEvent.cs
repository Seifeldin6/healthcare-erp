using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// Raised by Consultations when the platform owner suspends or reactivates a consultant account; Core notifies the
// consultant (CONSULTANT_STATUS_UPDATED). AccountStatus is "Active" or "Suspended".
public sealed record ConsultantStatusChangedIntegrationEvent(
    Guid ConsultantProfileId,
    Guid ConsultantUserId,
    string AccountStatus,
    string? Reason,
    DateTimeOffset OccurredAtUtc) : IntegrationEvent;
