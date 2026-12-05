namespace Erp.SharedKernel.Interfaces;

public sealed record ConsultantSubscriptionMetrics(
    int Total,
    int Active,
    int Pending,
    int Suspended,
    int Expired,
    int ExpiringWithin30Days);

public sealed record ConsultationPaymentTarget(
    Guid ConsultantProfileId,
    Guid ConsultantUserId,
    Guid? TenantId);

public interface IConsultantMetricsReader
{
    Task<ConsultantSubscriptionMetrics> GetSubscriptionMetricsAsync(CancellationToken ct = default);
    Task<ConsultationPaymentTarget?> GetConsultationPaymentTargetAsync(Guid consultationId, CancellationToken ct = default);
}
