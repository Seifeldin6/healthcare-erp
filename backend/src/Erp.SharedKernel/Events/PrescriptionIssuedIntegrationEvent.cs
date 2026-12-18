using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

public sealed record PrescriptionIssuedIntegrationEvent(
    Guid PrescriptionId,
    Guid ConsultationId,
    Guid PatientId,
    Guid ConsultantProfileId,
    string PrescriptionNumber,
    string PrescribedHerbsJson,
    DateTimeOffset IssuedAtUtc,
    string PrescribedMedicationsJson = "[]") : IntegrationEvent;
