using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// Raised by Consultations in the same transaction that completes a consultation; Core schedules the release of the
// consultant's ledger earnings for that consultation's payment (Payouts:HoldDays after CompletedAtUtc).
public sealed record ConsultationCompletedIntegrationEvent(
    Guid ConsultationId,
    Guid ConsultantUserId,
    Guid PatientId,
    DateTimeOffset CompletedAtUtc) : IntegrationEvent;
