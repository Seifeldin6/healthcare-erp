using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// Raised when the treating doctor adds, changes or removes an item of a visit prescription after the visit was completed.
// PrescribedMedicationsJson is the full current item list, so Core replaces the visit's entry in the clinical summary.
// TenantId (null in messages written before it existed) is the tenant that recorded the visit.
public sealed record HospitalPrescriptionChangedIntegrationEvent(
    Guid VisitId,
    Guid PatientId,
    string PrescriptionNumber,
    string PrescribedMedicationsJson,
    DateTimeOffset ChangedAtUtc,
    Guid? TenantId = null) : IntegrationEvent;
