namespace Erp.SharedKernel.Interfaces;

// An outpatient booking as another module needs it to validate an admission request: who, where, with whom, and how far
// the encounter got. Status is the booking status name; VisitCompletedAtUtc is set once the doctor completed the visit.
public sealed record OutpatientEncounterInfo(
    Guid BookingId,
    Guid TenantId,
    Guid BranchId,
    Guid PatientId,
    Guid DoctorUserId,
    string Status,
    DateTimeOffset? VisitCompletedAtUtc)
{
    public const string CheckedIn = "CheckedIn";
    public const string Completed = "Completed";
}

// Implemented by HospitalBookings.
public interface IOutpatientEncounterReader
{
    Task<OutpatientEncounterInfo?> GetEncounterAsync(Guid bookingId, CancellationToken ct = default);
}
