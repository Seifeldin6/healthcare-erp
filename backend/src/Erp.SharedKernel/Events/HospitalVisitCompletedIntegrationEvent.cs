using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// TenantId is the tenant that recorded the visit; Core stores it on the clinical summary entry so other tenants see the
// entry only with the patient's history-sharing consent. Messages written before it existed carry null.
public sealed record HospitalVisitCompletedIntegrationEvent(
    Guid VisitId,
    Guid BookingId,
    Guid PatientId,
    Guid HospitalCenterId,
    string HospitalName,
    Guid DoctorUserId,
    string DoctorName,
    string Specialty,
    DateTimeOffset VisitDateUtc,
    string Diagnosis,
    string? PrescriptionNumber,
    string PrescribedMedicationsJson,
    DateTimeOffset IssuedAtUtc,
    Guid? TenantId = null) : IntegrationEvent;
