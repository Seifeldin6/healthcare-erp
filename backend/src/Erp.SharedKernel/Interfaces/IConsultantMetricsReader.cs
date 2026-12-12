using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Pagination;

namespace Erp.SharedKernel.Interfaces;

// Consultant counts by account status. The shape predates the account status (consultants had subscriptions until task
// 12): Pending, Expired and ExpiringWithin30Days are always 0 and kept for existing clients.
public sealed record ConsultantSubscriptionMetrics(
    int Total,
    int Active,
    int Pending,
    int Suspended,
    int Expired,
    int ExpiringWithin30Days);

// Status is for display only; decisions use the typed flags. IsAwaitingPayment: AcceptedAwaitingPayment. IsAwaitingFeeApproval:
// the consultant changed the fee and the patient has not approved it. IsCancelled: Cancelled. HasValidSlotHold: no calendar
// slot, or the slot is still held for this consultation. IsRequestExpired: the request window (ExpiresAtUtc) has passed.
// ActingGuardianPatientId: set for a dependent child's consultation; that guardian (with an open link) is the payer.
public sealed record ConsultationPaymentTarget(
    Guid ConsultantProfileId,
    Guid ConsultantUserId,
    Guid? TenantId,
    Guid PatientId,
    decimal AgreedFeeAmount,
    string Status,
    bool IsAwaitingPayment,
    bool HasValidSlotHold,
    bool IsAwaitingFeeApproval,
    bool IsCancelled,
    bool IsRequestExpired,
    Guid? ActingGuardianPatientId = null);

// The platform owner console's consultant list, newest first unless Descending is false. UserIds, when set, restricts the
// list to those consultant accounts (Core resolves search and inactivity against its own user table first).
public sealed record ConsultantSubscriberQuery(
    ConsultantAccountStatus? Status,
    IReadOnlyCollection<Guid>? UserIds,
    bool Descending,
    int PageNumber,
    int PageSize,
    DateTimeOffset Now);

// Business data of the consultant subscriber only; never a patient, a consultation's content or a fee paid by a patient.
public sealed record ConsultantSubscriberRow(
    Guid ProfileId,
    Guid UserId,
    Guid? TenantId,
    string Specialization,
    string VerificationStatus,
    string AccountStatus,
    string? StatusReason,
    DateTimeOffset? StatusChangedAtUtc,
    bool IsAvailableForRequests,
    DateTimeOffset CreatedAtUtc,
    int ConsultationsCompletedLast30Days);

// Identity and state of one consultant profile, for Core routes keyed by the profile id (commission, payout hold, ledger).
public sealed record ConsultantAccountInfo(
    Guid ProfileId,
    Guid UserId,
    Guid? TenantId,
    string AccountStatus,
    string VerificationStatus);

public interface IConsultantMetricsReader
{
    Task<ConsultantSubscriptionMetrics> GetSubscriptionMetricsAsync(CancellationToken ct = default);
    Task<ConsultationPaymentTarget?> GetConsultationPaymentTargetAsync(Guid consultationId, CancellationToken ct = default);
    Task<PagedResult<ConsultantSubscriberRow>> ListConsultantSubscribersAsync(ConsultantSubscriberQuery query, CancellationToken ct = default);
    Task<ConsultantAccountInfo?> GetConsultantAccountAsync(Guid consultantProfileId, CancellationToken ct = default);
}
