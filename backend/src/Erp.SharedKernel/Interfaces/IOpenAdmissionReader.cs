namespace Erp.SharedKernel.Interfaces;

// A patient's open admissions (admitted, or discharge ordered) at a tenant. Implemented by Inpatient; Core uses it at merge
// time to decide which of the duplicate's admissions stay on the duplicate and to tell the desk.
public interface IOpenAdmissionReader
{
    Task<IReadOnlyList<Guid>> GetOpenAdmissionIdsAsync(Guid tenantId, Guid patientId, CancellationToken ct = default);
}
