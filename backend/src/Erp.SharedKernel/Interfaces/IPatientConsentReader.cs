using Erp.SharedKernel.Enums;

namespace Erp.SharedKernel.Interfaces;

public interface IPatientConsentReader
{
    // True while the patient has a granted, not withdrawn consent of this type. Cached briefly and evicted on every grant
    // or withdrawal, so a withdrawal applies to the next read.
    Task<bool> HasActiveConsentAsync(Guid patientId, ConsentType consentType, CancellationToken ct = default);
}
