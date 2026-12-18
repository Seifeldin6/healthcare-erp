namespace Erp.SharedKernel.Interfaces;

// Whether clinicians of one tenant may see a patient's records from other tenants (rules.md PATIENT HISTORY ACCESS,
// owner decision M-02). Callers have already established the care relationship; this answers only the cross-tenant part.
public interface ICrossTenantHistoryGate
{
    Task<CrossTenantHistoryDecision> EvaluateAsync(Guid patientId, Guid tenantId, CancellationToken ct = default);
}

// HistorySharing: the patient's platform-wide history-sharing consent is active. TenantApproved: the patient approved
// this tenant in the app (or booked there online themselves, or had a file there before the rule existed).
public sealed record CrossTenantHistoryDecision(bool HistorySharing, bool TenantApproved)
{
    public bool Allowed => HistorySharing && TenantApproved;
}
