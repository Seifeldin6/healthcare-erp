namespace Erp.SharedKernel.Interfaces;

public interface IConsultationConsentReader
{
    // True when the consultant (by user id) has a consultation with the patient for which the patient granted clinical summary
    // consent, from the request until 30 days after it was completed, cancelled, rejected or expired.
    Task<bool> HasClinicalSummaryConsentAsync(
        Guid patientId,
        Guid consultantUserId,
        CancellationToken ct = default);
}
