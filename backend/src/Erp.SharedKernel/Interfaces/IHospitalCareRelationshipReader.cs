namespace Erp.SharedKernel.Interfaces;

public interface IHospitalCareRelationshipReader
{
    // Doctor: the doctor of a Confirmed/CheckedIn/Completed booking for the patient in the doctor's tenant. Nurse: assigned
    // (and not unassigned) to the care team of such a booking. Both only inside the access window, from confirmation until
    // 30 days after the visit.
    Task<bool> HasActiveCareRelationshipAsync(
        Guid patientId,
        Guid staffUserId,
        string staffRole,
        Guid? staffTenantId,
        CancellationToken ct = default);

    // The patient has a Confirmed/CheckedIn/Completed booking at one of the tenant's centers inside the same window. Front
    // desk staff may record or read the patient's consent status only then.
    Task<bool> HasTenantBookingAsync(Guid patientId, Guid tenantId, CancellationToken ct = default);
}
