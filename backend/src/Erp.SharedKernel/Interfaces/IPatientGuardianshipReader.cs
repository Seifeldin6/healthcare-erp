namespace Erp.SharedKernel.Interfaces;

// Family links (Core). A guardian acts for a dependent (a child) from the guardian's own patient account: booking, paying,
// cancelling and reading the dependent's bookings and visits. A link is verified at a front desk, or created by the
// guardian in the app together with a new child record.
public interface IPatientGuardianshipReader
{
    // True for an open link from guardianPatientId to dependentPatientId, desk-verified or created by the guardian.
    Task<bool> IsGuardianOfAsync(Guid guardianPatientId, Guid dependentPatientId, CancellationToken ct = default);

    // True only for an open, desk-verified link (inpatient admission status needs the desk's check of the papers).
    Task<bool> IsDeskVerifiedGuardianOfAsync(Guid guardianPatientId, Guid dependentPatientId, CancellationToken ct = default);

    Task<IReadOnlyList<Guid>> GetDependentIdsAsync(Guid guardianPatientId, CancellationToken ct = default);
}
