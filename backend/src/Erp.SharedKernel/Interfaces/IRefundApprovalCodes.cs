namespace Erp.SharedKernel.Interfaces;

// What a refund approval code is bound to: a gateway payment (Core), the desk refund of a cancelled desk-paid booking
// (HospitalBookings), or one Inpatient deposit refund of an exact amount.
public static class RefundApprovalTargets
{
    public const string GatewayPayment = "Payment";
    public const string DeskBookingRefund = "DeskBookingRefund";
    public const string DepositRefund = "DepositRefund";
}

public sealed record RefundApprovalTarget(string Type, Guid Id, decimal? Amount = null);

// Issued is also the answer of CheckIssuerAsync when the caller may issue a code.
public enum RefundApprovalCodeIssueStatus
{
    Issued,
    IssuerNotAuthorized,
    NotEnabled
}

public sealed record RefundApprovalCodeIssue(
    RefundApprovalCodeIssueStatus Status,
    Guid? CodeId = null,
    string? Code = null,
    DateTimeOffset? ExpiresAtUtc = null);

public enum RefundApprovalCodeCheck
{
    Accepted,
    Missing,
    Invalid,
    Locked
}

public sealed record RefundApprovalCodeUse(RefundApprovalCodeCheck Result, Guid? CodeId);

// Refund approval codes of the "Reception with approval code" mode, implemented by Core: a 6-digit code, stored hashed,
// valid 5 minutes, single use, locked after 5 failed attempts and invalid once its issuer is no longer authorized; issue,
// use and every failed attempt are audited. A module that uses a code commits its own refund in its own transaction, so
// it gives the code back with RestoreAsync when that commit fails.
public interface IRefundApprovalCodes
{
    // Whether the caller may issue codes for the tenant at all (an authorized issuer, and the tenant in the approval code
    // mode). Issue routes call it before they read the target, so a caller who may not issue learns nothing about it.
    Task<RefundApprovalCodeIssueStatus> CheckIssuerAsync(Guid tenantId, Guid issuerUserId, CancellationToken ct = default);

    Task<RefundApprovalCodeIssue> IssueAsync(Guid tenantId, RefundApprovalTarget target, Guid issuerUserId, CancellationToken ct = default);

    Task<RefundApprovalCodeUse> UseAsync(Guid tenantId, RefundApprovalTarget target, string? submittedCode, Guid actorUserId, CancellationToken ct = default);

    Task RestoreAsync(Guid codeId, Guid actorUserId, CancellationToken ct = default);
}
