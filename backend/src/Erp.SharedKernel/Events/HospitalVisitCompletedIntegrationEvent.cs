using MediatR;

namespace Erp.SharedKernel.Events;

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
    DateTimeOffset IssuedAtUtc) : INotification;
