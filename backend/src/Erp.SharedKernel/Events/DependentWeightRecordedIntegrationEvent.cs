using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// The weight a guardian entered or confirmed on a consultation request for a dependent child; Core stores it on the child's
// record with the time and the guardian who recorded it.
public sealed record DependentWeightRecordedIntegrationEvent(
    Guid ConsultationId,
    Guid DependentPatientId,
    Guid GuardianPatientId,
    Guid GuardianUserId,
    decimal WeightKg,
    DateTimeOffset RecordedAtUtc) : IntegrationEvent;
