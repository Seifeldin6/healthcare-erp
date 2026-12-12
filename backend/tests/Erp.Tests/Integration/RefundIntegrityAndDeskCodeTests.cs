using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Accounting.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.Modules.Inpatient.Endpoints;
using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

// Refund completion races (L-05), client disconnects during a refund (L-07), approval codes used in the claim transaction
// (L-08), and approval codes for desk refunds of bookings and Inpatient deposit refunds.
[Collection("IntegrationTests")]
public class RefundIntegrityAndDeskCodeTests
{
    private const string WithInpatient = "[\"HospitalBookings\",\"Inpatient\"]";
    private static readonly JsonSerializerOptions Json = TestAuthHelper.JsonOptions;
    private readonly ErpTestWebApplicationFactory _factory;

    public RefundIntegrityAndDeskCodeTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RefundCompletedAfterTheSweeperMovedItToManualReview_CompletesNothingDownstream_UntilApprovedAgain()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);

        // The stuck-refund sweeper moves the payment to manual review while the gateway call is still running.
        spy.OnRefund = async _ =>
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await db.Payments.Where(p => p.Id == paymentId && p.Status == PaymentStatus.Refunding)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.Status, PaymentStatus.RequiresManualReview)
                    .SetProperty(p => p.ManualReviewReason, "Refund did not complete at the payment gateway in time."));
        };

        await ScenarioHelper.AssertErrorAsync(await ApprovePayment(tenant.TenantAdmin.Client, paymentId), HttpStatusCode.Conflict, "PAYMENT_REQUIRES_MANUAL_REVIEW");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var payment = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
            Assert.Equal(PaymentStatus.RequiresManualReview, payment.Status);
            Assert.NotNull(payment.RefundReferenceId);
            Assert.Contains(payment.RefundReferenceId!, payment.ManualReviewReason);
            Assert.False(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.ApproveRefund && a.EntityId == paymentId.ToString()));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.RefundCompletedDuringManualReview && a.EntityId == paymentId.ToString()));
            Assert.Equal(0, await RefundEventsAsync(db, paymentId));
        }

        // The reviewer approves again: the gateway replays the same refund and everything downstream completes once.
        spy.OnRefund = null;
        Assert.Equal(HttpStatusCode.OK, (await ApprovePayment(tenant.TenantAdmin.Client, paymentId)).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(PaymentStatus.Refunded, (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
            Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.ActionType == AuditActionType.ApproveRefund && a.EntityId == paymentId.ToString()));
            Assert.Equal(1, await RefundEventsAsync(db, paymentId));
        }

        Assert.Equal([paymentId.ToString(), paymentId.ToString()], spy.RefundIdempotencyKeys.ToArray());
    }

    [Fact]
    public async Task ClientDisconnectDuringTheGatewayRefund_DoesNotLeaveThePaymentRefunding()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        spy.OnRefund = async ct =>
        {
            entered.TrySetResult();
            await release.Task;
            ct.ThrowIfCancellationRequested();
        };

        using var disconnect = new CancellationTokenSource();
        var request = tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/tenant/payments/{paymentId}/approve-refund", new RefundEndpoints.ApproveRefundRequest("Cancelled ahead of time"), Json, disconnect.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
        disconnect.Cancel();
        release.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(30)));

        Assert.Equal(PaymentStatus.Refunded, await WaitForPaymentStatusAsync(factory, paymentId, PaymentStatus.Refunded));
    }

    [Fact]
    public async Task ApprovalCode_IsNotSpent_WhenTheRefundClaimLosesARace()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);
        await SetModeAsync(tenant, RefundApprovalMode.ReceptionWithApprovalCode);
        var code = await IssuePaymentCodeAsync(tenant.TenantAdmin.Client, paymentId);

        // Another writer holds the payment row; the reception's claim waits for it and then finds the payment refunded.
        using var lockScope = factory.Services.CreateScope();
        var lockDb = lockScope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Task<HttpResponseMessage> approval;
        await using (var lockTx = await lockDb.Database.BeginTransactionAsync())
        {
            await lockDb.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM core.payments WHERE \"Id\" = {paymentId} FOR UPDATE");
            approval = ApprovePayment(tenant.Reception.Client, paymentId, code.Code);
            await WaitForLockWaitAsync(factory.Services, approval);
            await lockDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE core.payments SET \"Status\" = 'Refunded' WHERE \"Id\" = {paymentId}");
            await lockTx.CommitAsync();
        }

        await ScenarioHelper.AssertErrorAsync(await approval.WaitAsync(TimeSpan.FromSeconds(30)), HttpStatusCode.Conflict, "PAYMENT_ALREADY_REFUNDED");
        Assert.Equal(0, spy.RefundCalls);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var stored = await db.RefundApprovalCodes.AsNoTracking().SingleAsync(c => c.Id == code.CodeId);
        Assert.Null(stored.UsedAtUtc);
        Assert.Equal(0, stored.FailedAttempts);
        Assert.False(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.UseRefundApprovalCode && a.EntityId == code.CodeId.ToString()));
    }

    [Fact]
    public async Task GatewayTimeoutAfterTheClaim_MovesThePaymentToManualReview_NeverBackToItsPriorStatus()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);

        // The gateway may have refunded the money before the response was lost: an unknown outcome, never "no refund".
        spy.OnRefund = _ => throw new TaskCanceledException("Spy gateway timed out while refunding.");
        await ScenarioHelper.AssertErrorAsync(await ApprovePayment(tenant.TenantAdmin.Client, paymentId), HttpStatusCode.Conflict, "PAYMENT_REQUIRES_MANUAL_REVIEW");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var payment = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
            Assert.Equal(PaymentStatus.RequiresManualReview, payment.Status);
            Assert.False(string.IsNullOrWhiteSpace(payment.ManualReviewReason));
            var moved = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.PaymentRequiresManualReview && a.EntityId == paymentId.ToString());
            Assert.Equal(tenant.TenantAdmin.UserId, moved.UserId);
            Assert.False(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.ApproveRefund && a.EntityId == paymentId.ToString()));
            Assert.True(await db.Notifications.AnyAsync(n => n.RecipientUserId == tenant.TenantAdmin.UserId && n.Type == "REFUND_STUCK"));
            Assert.Equal(0, await RefundEventsAsync(db, paymentId));
        }

        // After checking the gateway, approving again replays the same refund and completes it once.
        spy.OnRefund = null;
        Assert.Equal(HttpStatusCode.OK, (await ApprovePayment(tenant.TenantAdmin.Client, paymentId)).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(PaymentStatus.Refunded, (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
            Assert.Equal(1, await RefundEventsAsync(db, paymentId));
        }

        Assert.Equal([paymentId.ToString(), paymentId.ToString()], spy.RefundIdempotencyKeys.ToArray());
    }

    [Fact]
    public async Task RefundConfirmedAfterTheClaimWasLost_IsNeverLeftUnflagged_AndAnAlreadyRefundedPaymentGetsNoExtraRecord()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var completedElsewhere = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);
        var revertedElsewhere = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[1].Id);

        // Another approver completed the refund through its own claim while this gateway call ran.
        spy.OnRefund = _ => SetPaymentStatusAsync(factory, completedElsewhere, PaymentStatus.Refunded);
        await ScenarioHelper.AssertErrorAsync(await ApprovePayment(tenant.TenantAdmin.Client, completedElsewhere), HttpStatusCode.Conflict, "PAYMENT_ALREADY_REFUNDED");

        // Another request put the payment back to its prior status while this gateway call ran: the confirmed refund is
        // kept on the payment in manual review, never lost on a payment that looks unrefunded.
        spy.OnRefund = _ => SetPaymentStatusAsync(factory, revertedElsewhere, PaymentStatus.RefundPending);
        await ScenarioHelper.AssertErrorAsync(await ApprovePayment(tenant.TenantAdmin.Client, revertedElsewhere), HttpStatusCode.Conflict, "PAYMENT_REQUIRES_MANUAL_REVIEW");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.False(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.RefundCompletedDuringManualReview && a.EntityId == completedElsewhere.ToString()));
        Assert.False(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.ApproveRefund && a.EntityId == completedElsewhere.ToString()));

        var reverted = await db.Payments.AsNoTracking().SingleAsync(p => p.Id == revertedElsewhere);
        Assert.Equal(PaymentStatus.RequiresManualReview, reverted.Status);
        Assert.NotNull(reverted.RefundReferenceId);
        Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.RefundCompletedDuringManualReview && a.EntityId == revertedElsewhere.ToString()));
        Assert.Equal(0, await RefundEventsAsync(db, revertedElsewhere));
    }

    [Fact]
    public async Task DeclinedRefund_RevertsOnlyItsOwnClaim_NeverAClaimAnotherApproverMadeMeanwhile()
    {
        var (spy, factory) = ScenarioHelper.CreateSpyFactory(_factory);
        await using var _ = factory;
        var s = new ScenarioHelper(factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var paymentId = await s.CreateRefundPendingPaymentAsync(patient.Client, slots[0].Id);

        // The sweeper released this claim and another approver claimed the payment again before the decline arrived.
        spy.OnRefund = async _ =>
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await db.Payments.Where(p => p.Id == paymentId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(p => p.Status, PaymentStatus.Refunding)
                    .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow.AddSeconds(1)));
        };
        spy.FailRefunds = true;

        await ScenarioHelper.AssertErrorAsync(await ApprovePayment(tenant.TenantAdmin.Client, paymentId), HttpStatusCode.Conflict, "REFUND_GATEWAY_FAILED");

        using var check = factory.Services.CreateScope();
        var checkDb = check.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(PaymentStatus.Refunding, (await checkDb.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
    }

    [Fact]
    public async Task DeskRefundCode_IsGivenBack_WhenTheRefundItApprovedCannotBeSaved()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        await SetModeAsync(tenant, RefundApprovalMode.ReceptionWithApprovalCode);
        var bookingId = await PendingDeskRefundAsync(tenant, patient.PatientId);
        var code = await IssueDeskCodeOkAsync(tenant.TenantAdmin.Client, bookingId);

        // The code row is held while the refund uses it; meanwhile another request changes the booking.
        using var lockScope = _factory.Services.CreateScope();
        var lockDb = lockScope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Task<HttpResponseMessage> refund;
        await using (var lockTx = await lockDb.Database.BeginTransactionAsync())
        {
            await lockDb.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM core.refund_approval_codes WHERE \"Id\" = {code.CodeId} FOR UPDATE");
            refund = DeskRefund(tenant.Reception.Client, bookingId, code.Code);
            await WaitForLockWaitAsync(_factory.Services, refund, "refund_approval_codes");
            using (var bookingScope = _factory.Services.CreateScope())
            {
                var bookingDb = bookingScope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
                await bookingDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE hospital_bookings.bookings SET \"Status\" = \"Status\" WHERE \"Id\" = {bookingId}");
            }

            await lockTx.CommitAsync();
        }

        await ScenarioHelper.AssertErrorAsync(await refund.WaitAsync(TimeSpan.FromSeconds(30)), HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");
        Assert.Null(await CodeUsedAtAsync(code.CodeId));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.True(await db.AuditLogs.AnyAsync(a => a.ActionType == AuditActionType.RestoreRefundApprovalCode && a.EntityId == code.CodeId.ToString()));
        }

        // The same code still approves the refund it was issued for, once.
        Assert.Equal(HttpStatusCode.OK, (await DeskRefund(tenant.Reception.Client, bookingId, code.Code)).StatusCode);
        Assert.NotNull(await CodeUsedAtAsync(code.CodeId));
    }

    [Fact]
    public async Task DepositRefundCode_IsNotSpentByARefusedRefund_AndIsBoundToItsAdmission()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var patient = await s.RegisterPatientAsync(tenant.TenantId);
        var second = await s.RegisterPatientAsync(tenant.TenantId);
        await SetModeAsync(tenant, RefundApprovalMode.ReceptionWithApprovalCode);
        var admin = tenant.TenantAdmin.Client;
        var reception = tenant.Reception.Client;

        var (bedId, roomTypeCode) = await SetUpBedAsync(tenant);
        await PriceStayAsync(tenant, roomTypeCode, 200m);
        var admission = await AdmitAsync(tenant, bedId, patient.PatientId);
        await DepositAsync(admin, admission, 1000m);
        await DischargeAsync(tenant, admission);
        var unpaid = await WaitForUnpaidChargesAsync(admin, admission);
        Assert.True(unpaid >= 200m, $"Unpaid charges: {unpaid}");
        var refundable = 1000m - unpaid;

        var (otherBedId, _) = await SetUpBedAsync(tenant);
        var otherAdmission = await AdmitAsync(tenant, otherBedId, second.PatientId);
        await DepositAsync(admin, otherAdmission, 1000m);
        await DischargeAsync(tenant, otherAdmission);

        // No code above what is left after the unpaid charges.
        await ScenarioHelper.AssertErrorAsync(await IssueDepositCode(admin, admission, refundable + 1m), HttpStatusCode.Conflict, "DEPOSIT_REFUND_UNPAID_CHARGES");
        var code = await IssueDepositCodeOkAsync(admin, admission, refundable);

        // Bound to its admission: the same amount on another admission is refused.
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(reception, otherAdmission, refundable, code.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");

        // The balance shrinks after the code was issued: the running bill rule refuses the refund before the code is used,
        // and Reception cannot override the unpaid charges even with a valid code.
        Assert.Equal(HttpStatusCode.Created, (await RefundDeposit(admin, admission, 100m)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(reception, admission, refundable, code.Code), HttpStatusCode.Conflict, "DEPOSIT_REFUND_UNPAID_CHARGES");
        await ScenarioHelper.AssertErrorAsync(await reception.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admission}/deposit-refunds",
            new RefundDepositRequest(refundable, DepositMethod.Cash, "Unused deposit", OverrideUnpaidCharges: true, ApprovalCode: code.Code), Json), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Null(await CodeUsedAtAsync(code.CodeId));

        // Once the balance is back, the same code approves exactly its refund.
        await DepositAsync(admin, admission, 100m);
        Assert.Equal(HttpStatusCode.Created, (await RefundDeposit(reception, admission, refundable, code.Code)).StatusCode);
        Assert.NotNull(await CodeUsedAtAsync(code.CodeId));
        Assert.Equal(unpaid, await BalanceAsync(admin, admission));
    }

    [Fact]
    public async Task DeskBookingRefund_InCodeMode_NeedsACodeBoundToTheBooking_WithExpiryLockoutSingleUseAndAudit()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        await SetModeAsync(tenant, RefundApprovalMode.ReceptionWithApprovalCode);
        var reception = tenant.Reception.Client;

        var first = await PendingDeskRefundAsync(tenant, patient.PatientId);
        var second = await PendingDeskRefundAsync(tenant, patient.PatientId);
        var foreign = await PendingDeskRefundAsync(other, patient.PatientId);

        await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, first), HttpStatusCode.BadRequest, "APPROVAL_CODE_REQUIRED");

        // Issuers: the TenantAdmin, or a doctor or nurse with the grant; never Reception, SuperAdmin or another tenant.
        Assert.Equal(HttpStatusCode.Forbidden, (await IssueDeskCode(reception, first)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await IssueDeskCode(sa, first)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await IssueDeskCode(tenant.Doctor.Client, first), HttpStatusCode.Forbidden, "FORBIDDEN");
        // A caller who may not issue codes learns nothing about the booking: no 404 for an unknown id, no 409 for a
        // booking without a pending desk refund.
        await ScenarioHelper.AssertErrorAsync(await IssueDeskCode(tenant.Doctor.Client, Guid.NewGuid()), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await IssueDeskCode(tenant.Nurse.Client, await DeskPaidBookingAsync(tenant, patient.PatientId)), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await IssueDeskCode(other.TenantAdmin.Client, first), HttpStatusCode.Conflict, "APPROVAL_CODE_NOT_ENABLED");
        await ScenarioHelper.AssertErrorAsync(await IssueDeskCode(other.TenantAdmin.Client, foreign), HttpStatusCode.Conflict, "APPROVAL_CODE_NOT_ENABLED");
        await SetModeAsync(other, RefundApprovalMode.ReceptionWithApprovalCode);
        await ScenarioHelper.AssertErrorAsync(await IssueDeskCode(other.TenantAdmin.Client, first), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");

        var code = await IssueDeskCodeOkAsync(tenant.TenantAdmin.Client, first);
        Assert.Matches("^[0-9]{6}$", code.Code);
        Assert.Equal(first, code.BookingId);

        // Bound to the booking: another booking, a wrong code and another tenant's desk are refused; nothing is refunded.
        await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, second, code.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, first, WrongCode(code.Code)), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        await ScenarioHelper.AssertErrorAsync(await DeskRefund(other.Reception.Client, first, code.Code), HttpStatusCode.NotFound, "BOOKING_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await DeskRefund(sa, first, code.Code)).StatusCode);

        var refunded = await DeskRefund(reception, first, code.Code);
        Assert.Equal(HttpStatusCode.OK, refunded.StatusCode);
        Assert.Equal("RefundedAtDesk", (await refunded.Content.ReadFromJsonAsync<BookingResponse>(Json))!.PaymentStatus);
        await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, first, code.Code), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        // Expired, locked after five wrong attempts, and revoked with the issuer's grant.
        var expiring = await IssueDeskCodeOkAsync(tenant.TenantAdmin.Client, second);
        await ExpireAsync(expiring.CodeId);
        await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, second, expiring.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");

        var limited = await IssueDeskCodeOkAsync(tenant.TenantAdmin.Client, second);
        for (var i = 0; i < 5; i++)
            await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, second, WrongCode(limited.Code)), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, second, limited.Code), HttpStatusCode.Forbidden, "APPROVAL_CODE_LOCKED");

        Assert.Equal(HttpStatusCode.OK, (await SetPermission(tenant.TenantAdmin.Client, tenant.Nurse.UserId, true)).StatusCode);
        var fromNurse = await IssueDeskCodeOkAsync(tenant.Nurse.Client, second);
        Assert.Equal(HttpStatusCode.OK, (await SetPermission(tenant.TenantAdmin.Client, tenant.Nurse.UserId, false)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await DeskRefund(reception, second, fromNurse.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");

        // The TenantAdmin never needs a code.
        Assert.Equal(HttpStatusCode.OK, (await DeskRefund(tenant.TenantAdmin.Client, second)).StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var approval = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.ApproveDeskRefund && a.EntityId == first.ToString());
        Assert.Equal(tenant.Reception.UserId, approval.UserId);
        Assert.Equal(code.CodeId.ToString(), JsonValue(approval.NewValuesJson, "ApprovalCodeId"));
        var use = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.UseRefundApprovalCode && a.EntityId == code.CodeId.ToString());
        Assert.Equal(RefundApprovalTargets.DeskBookingRefund, JsonValue(use.NewValuesJson, "TargetType"));
        var failures = await db.AuditLogs.AsNoTracking()
            .Where(a => a.ActionType == AuditActionType.FailedRefundApprovalCode && a.UserId == tenant.Reception.UserId)
            .Select(a => a.NewValuesJson!)
            .ToListAsync();
        var kinds = failures.Select(f => JsonValue(f, "Failure")).ToList();
        foreach (var kind in new[] { "NoActiveCode", "WrongCode", "Expired", "AttemptLimitReached" })
            Assert.Contains(kind, kinds);
        Assert.All(failures, f => Assert.DoesNotContain(code.Code, f));
        var issue = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.IssueRefundApprovalCode && a.EntityId == code.CodeId.ToString());
        Assert.DoesNotContain(code.Code, issue.NewValuesJson ?? string.Empty);
        Assert.NotEqual(code.Code, (await db.RefundApprovalCodes.AsNoTracking().SingleAsync(c => c.Id == code.CodeId)).CodeHash);
    }

    [Fact]
    public async Task DepositRefund_InCodeMode_NeedsACodeBoundToTheAdmissionAndAmount_AndKeepsTheRunningBillRule()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync(WithInpatient);
        var other = await s.ProvisionTenantAsync(WithInpatient);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync(tenant.TenantId);
        await SetModeAsync(tenant, RefundApprovalMode.ReceptionWithApprovalCode);
        var reception = tenant.Reception.Client;

        var (bedId, _) = await SetUpBedAsync(tenant);
        var admission = await AdmitAsync(tenant, bedId, patient.PatientId);
        await DepositAsync(tenant.TenantAdmin.Client, admission, 1000m);

        // No code for an admission that is still open.
        await ScenarioHelper.AssertErrorAsync(await IssueDepositCode(tenant.TenantAdmin.Client, admission, 300m), HttpStatusCode.Conflict, "DEPOSIT_REFUND_NOT_ALLOWED");
        await DischargeAsync(tenant, admission);

        Assert.Equal(HttpStatusCode.Forbidden, (await IssueDepositCode(reception, admission, 300m)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await IssueDepositCode(sa, admission, 300m)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await IssueDepositCode(tenant.Nurse.Client, admission, 300m), HttpStatusCode.Forbidden, "FORBIDDEN");

        // A caller who may not issue codes, or a tenant without the code mode, never sees the balance, the unpaid charges or
        // the admission's state: those checks run only after the issuer and the mode.
        foreach (var refused in new[]
                 {
                     await IssueDepositCode(tenant.Nurse.Client, admission, 999999m),
                     await IssueDepositCode(tenant.Doctor.Client, admission, 999999m),
                     await IssueDepositCode(tenant.Doctor.Client, Guid.NewGuid(), 1m)
                 })
        {
            var body = await refused.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Contains("FORBIDDEN", body);
            Assert.DoesNotContain("1000.00", body);
        }

        var notEnabled = await IssueDepositCode(other.TenantAdmin.Client, admission, 999999m);
        Assert.DoesNotContain("1000.00", await notEnabled.Content.ReadAsStringAsync());
        await ScenarioHelper.AssertErrorAsync(notEnabled, HttpStatusCode.Conflict, "APPROVAL_CODE_NOT_ENABLED");
        await SetModeAsync(other, RefundApprovalMode.ReceptionWithApprovalCode);
        await ScenarioHelper.AssertErrorAsync(await IssueDepositCode(other.TenantAdmin.Client, admission, 300m), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await IssueDepositCode(tenant.TenantAdmin.Client, admission, 5000m), HttpStatusCode.Conflict, "DEPOSIT_REFUND_EXCEEDS_BALANCE");

        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(reception, admission, 300m), HttpStatusCode.BadRequest, "APPROVAL_CODE_REQUIRED");

        var code = await IssueDepositCodeOkAsync(tenant.TenantAdmin.Client, admission, 300m);
        Assert.Equal(300m, code.Amount);

        // Bound to the amount and the admission; refused attempts never record a refund.
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(reception, admission, 200m, code.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(reception, admission, 300m, WrongCode(code.Code)), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        // The other tenant is in the code mode too, so only tenant isolation refuses its Reception.
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(other.Reception.Client, admission, 300m, code.Code), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(other.TenantAdmin.Client, admission, 300m), HttpStatusCode.NotFound, "ADMISSION_NOT_FOUND");
        Assert.Equal(HttpStatusCode.Forbidden, (await RefundDeposit(sa, admission, 300m, code.Code)).StatusCode);
        Assert.Equal(1000m, await BalanceAsync(tenant.TenantAdmin.Client, admission));

        Assert.Equal(HttpStatusCode.Created, (await RefundDeposit(reception, admission, 300m, code.Code)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(reception, admission, 300m, code.Code), HttpStatusCode.Forbidden, "INVALID_APPROVAL_CODE");
        Assert.Equal(700m, await BalanceAsync(tenant.TenantAdmin.Client, admission));

        // A code never lets Reception refund more than the balance, and Reception still cannot override unpaid charges.
        var bigCode = await IssueDepositCodeOkAsync(tenant.TenantAdmin.Client, admission, 700m);
        await ScenarioHelper.AssertErrorAsync(await RefundDeposit(reception, admission, 800m, bigCode.Code), HttpStatusCode.Conflict, "DEPOSIT_REFUND_EXCEEDS_BALANCE");

        // A doctor with the grant issues codes too.
        Assert.Equal(HttpStatusCode.OK, (await SetPermission(tenant.TenantAdmin.Client, tenant.Doctor.UserId, true)).StatusCode);
        var doctorCode = await IssueDepositCodeOkAsync(tenant.Doctor.Client, admission, 100m);
        Assert.Equal(HttpStatusCode.Created, (await RefundDeposit(reception, admission, 100m, doctorCode.Code)).StatusCode);
        Assert.Equal(600m, await BalanceAsync(tenant.TenantAdmin.Client, admission));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var refundAudits = await db.AuditLogs.AsNoTracking()
            .Where(a => a.ActionType == AuditActionType.RefundAdmissionDeposit && a.TenantId == tenant.TenantId)
            .Select(a => a.NewValuesJson!)
            .ToListAsync();
        Assert.Contains(refundAudits, a => JsonValue(a, "ApprovalCodeId") == code.CodeId.ToString());
        Assert.Contains(refundAudits, a => JsonValue(a, "ApprovalCodeId") == doctorCode.CodeId.ToString());
        var amountFailure = await db.AuditLogs.AsNoTracking()
            .Where(a => a.ActionType == AuditActionType.FailedRefundApprovalCode && a.EntityId == code.CodeId.ToString())
            .Select(a => a.NewValuesJson!)
            .ToListAsync();
        Assert.Contains(amountFailure, f => JsonValue(f, "Failure") == "AmountMismatch");
    }

    private static Task<HttpResponseMessage> ApprovePayment(HttpClient client, Guid paymentId, string? code = null)
        => client.PostAsJsonAsync($"/api/tenant/payments/{paymentId}/approve-refund", new RefundEndpoints.ApproveRefundRequest("Cancelled ahead of time", code), Json);

    private static async Task<RefundApprovalEndpoints.RefundApprovalCodeResponse> IssuePaymentCodeAsync(HttpClient client, Guid paymentId)
    {
        var res = await client.PostAsync($"/api/tenant/payments/{paymentId}/approval-codes", null);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<RefundApprovalEndpoints.RefundApprovalCodeResponse>(Json))!;
    }

    private static Task<HttpResponseMessage> DeskRefund(HttpClient client, Guid bookingId, string? code = null)
        => client.PostAsJsonAsync($"/api/v1/hospital-bookings/bookings/{bookingId}/desk-refund", new DeskRefundRequest(code), Json);

    private static Task<HttpResponseMessage> IssueDeskCode(HttpClient client, Guid bookingId)
        => client.PostAsync($"/api/v1/hospital-bookings/bookings/{bookingId}/desk-refund/approval-codes", null);

    private static async Task<DeskRefundApprovalCodeResponse> IssueDeskCodeOkAsync(HttpClient client, Guid bookingId)
    {
        var res = await IssueDeskCode(client, bookingId);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<DeskRefundApprovalCodeResponse>(Json))!;
    }

    private static Task<HttpResponseMessage> IssueDepositCode(HttpClient client, Guid admissionId, decimal amount)
        => client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/deposit-refunds/approval-codes", new IssueDepositRefundApprovalCodeRequest(amount), Json);

    private static async Task<DepositRefundApprovalCodeResponse> IssueDepositCodeOkAsync(HttpClient client, Guid admissionId, decimal amount)
    {
        var res = await IssueDepositCode(client, admissionId, amount);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<DepositRefundApprovalCodeResponse>(Json))!;
    }

    private static Task<HttpResponseMessage> RefundDeposit(HttpClient client, Guid admissionId, decimal amount, string? code = null)
        => client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/deposit-refunds",
            new RefundDepositRequest(amount, DepositMethod.Cash, "Unused deposit", ApprovalCode: code), Json);

    private static async Task<decimal> BalanceAsync(HttpClient client, Guid admissionId)
        => (await client.GetFromJsonAsync<AdmissionDepositsResponse>($"/api/v1/inpatient/admissions/{admissionId}/deposits", Json))!.Balance;

    private static Task<HttpResponseMessage> SetPermission(HttpClient tenantAdmin, Guid userId, bool canIssue)
        => tenantAdmin.PutAsJsonAsync($"/api/tenant/staff/{userId}/refund-code-permission",
            new RefundApprovalEndpoints.UpdateRefundCodePermissionRequest(canIssue, "Desk workflow"), Json);

    private static async Task SetModeAsync(TenantScenario tenant, RefundApprovalMode mode)
    {
        var res = await tenant.TenantAdmin.Client.PutAsJsonAsync(
            "/api/tenant/refund-settings", new RefundApprovalEndpoints.UpdateRefundSettingsRequest(mode, "Desk workflow"), Json);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    // A cash walk-in cancelled by Reception outside the "Reception allowed" mode leaves its refund pending at the desk.
    private static async Task<Guid> PendingDeskRefundAsync(TenantScenario tenant, Guid patientId)
    {
        var bookingId = await DeskPaidBookingAsync(tenant, patientId);
        var cancel = await tenant.Reception.Client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{bookingId}/cancel", new CancelBookingRequest("Patient left"), Json);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal("RefundPending", (await cancel.Content.ReadFromJsonAsync<BookingResponse>(Json))!.PaymentStatus);
        return bookingId;
    }

    private static async Task<Guid> DeskPaidBookingAsync(TenantScenario tenant, Guid patientId)
    {
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var walkIn = await tenant.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in", new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, slots[0].Id), Json);
        Assert.Equal(HttpStatusCode.Created, walkIn.StatusCode);
        return (await walkIn.Content.ReadFromJsonAsync<BookingResponse>(Json))!.Id;
    }

    private static async Task<(Guid BedId, string RoomTypeCode)> SetUpBedAsync(TenantScenario tenant)
    {
        var admin = tenant.TenantAdmin.Client;
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var typeResponse = await admin.PostAsJsonAsync("/api/v1/inpatient/room-types", new CreateRoomTypeRequest($"WARD{suffix}", "Ward bed"), Json);
        Assert.Equal(HttpStatusCode.Created, typeResponse.StatusCode);
        var roomType = (await typeResponse.Content.ReadFromJsonAsync<RoomTypeResponse>(Json))!;
        var wardResponse = await admin.PostAsJsonAsync("/api/v1/inpatient/wards", new CreateWardRequest(tenant.CenterId, $"W{suffix}", "Medical ward", WardType.Medical, GenderPolicy.Mixed), Json);
        Assert.Equal(HttpStatusCode.Created, wardResponse.StatusCode);
        var ward = (await wardResponse.Content.ReadFromJsonAsync<WardResponse>(Json))!;
        var roomResponse = await admin.PostAsJsonAsync($"/api/v1/inpatient/wards/{ward.Id}/rooms", new CreateRoomRequest("R1", roomType.Id), Json);
        Assert.Equal(HttpStatusCode.Created, roomResponse.StatusCode);
        var room = (await roomResponse.Content.ReadFromJsonAsync<RoomResponse>(Json))!;
        var bedResponse = await admin.PostAsJsonAsync($"/api/v1/inpatient/rooms/{room.Id}/beds", new CreateBedRequest("B1"), Json);
        Assert.Equal(HttpStatusCode.Created, bedResponse.StatusCode);
        return ((await bedResponse.Content.ReadFromJsonAsync<BedResponse>(Json))!.Id, roomType.Code);
    }

    private static async Task<Guid> AdmitAsync(TenantScenario tenant, Guid bedId, Guid patientId)
    {
        var response = await tenant.Reception.Client.PostAsJsonAsync("/api/v1/inpatient/admissions",
            new AdmitPatientRequest(bedId, PatientId: patientId, AttendingDoctorUserId: tenant.Doctor.UserId, AdmissionType: AdmissionType.Emergency), Json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, raw);
        return JsonSerializer.Deserialize<AdmissionResponse>(raw, Json)!.Id;
    }

    private static async Task DepositAsync(HttpClient client, Guid admissionId, decimal amount)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/deposits", new RecordDepositRequest(amount, DepositMethod.Cash), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task DischargeAsync(TenantScenario tenant, Guid admissionId)
    {
        var order = new OrderDischargeRequest(DischargeType.Routine, new DischargeSummaryRequest("J18.9", "Stable."));
        Assert.Equal(HttpStatusCode.OK, (await tenant.Doctor.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/discharge-order", order, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync($"/api/v1/inpatient/admissions/{admissionId}/discharge", new DischargePatientRequest(), Json)).StatusCode);
    }

    private async Task ExpireAsync(Guid codeId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        await db.RefundApprovalCodes.Where(c => c.Id == codeId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
    }

    private static async Task<int> RefundEventsAsync(CoreDbContext db, Guid paymentId)
    {
        var eventType = typeof(PaymentRefundedIntegrationEvent).FullName!;
        var payloads = await db.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.EventType.StartsWith(eventType))
            .Select(m => m.Payload)
            .ToListAsync();
        return payloads.Count(p => p.Contains(paymentId.ToString()));
    }

    private static async Task<PaymentStatus> WaitForPaymentStatusAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid paymentId, PaymentStatus expected)
    {
        var status = PaymentStatus.Refunding;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            status = (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status;
            if (status == expected)
                return status;
            await Task.Delay(100);
        }

        return status;
    }

    // Polled outside the lock-holding transaction: pg_stat_activity is a snapshot that stays fixed inside a transaction.
    private static async Task WaitForLockWaitAsync(IServiceProvider services, Task<HttpResponseMessage> request, string table = "payments")
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (request.IsCompleted)
                throw new Xunit.Sdk.XunitException($"The refund finished without waiting: {(int)request.Result.StatusCode} {await request.Result.Content.ReadAsStringAsync()}");
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var waiting = await db.Database.SqlQuery<int>(
                $"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query ILIKE {"%" + table + "%"}")
                .SingleAsync();
            if (waiting > 0)
                return;
            await Task.Delay(50);
        }

        throw new Xunit.Sdk.XunitException($"The refund never waited for the {table} row.");
    }

    private static async Task SetPaymentStatusAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, Guid paymentId, PaymentStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        await db.Payments.Where(p => p.Id == paymentId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.Status, status));
    }

    private async Task<DateTimeOffset?> CodeUsedAtAsync(Guid codeId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        return (await db.RefundApprovalCodes.AsNoTracking().SingleAsync(c => c.Id == codeId)).UsedAtUtc;
    }

    private static async Task<decimal> WaitForUnpaidChargesAsync(HttpClient client, Guid admissionId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var bill = await client.GetFromJsonAsync<RunningBillResponse>($"/api/v1/billing/running-bills/Inpatient/{admissionId}", Json);
            if (bill!.OnAccountTotal > 0m)
                return bill.OnAccountTotal;
            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException("No on-account charge reached the running bill.");
    }

    private static async Task PriceStayAsync(TenantScenario tenant, string roomTypeCode, decimal price)
    {
        var admin = tenant.TenantAdmin.Client;
        var service = await admin.PostAsJsonAsync("/api/v1/billing/services", new { serviceType = ChargeableServiceTypes.InpatientStay, code = roomTypeCode, name = "Ward bed per day", unit = "PerDay" }, Json);
        Assert.Equal(HttpStatusCode.Created, service.StatusCode);
        var serviceId = (await service.Content.ReadFromJsonAsync<BillableServiceResponse>(Json))!.Id;
        var list = await admin.PostAsJsonAsync("/api/v1/billing/price-lists", new { name = "Self-pay", kind = "SelfPay", isDefault = true }, Json);
        Assert.Equal(HttpStatusCode.Created, list.StatusCode);
        var listId = (await list.Content.ReadFromJsonAsync<PriceListResponse>(Json))!.Id;
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/v1/billing/price-lists/{listId}/items/{serviceId}", new { unitPrice = price }, Json)).StatusCode);
    }

    private static string? JsonValue(string? json, string property)
        => json is null ? null : JsonDocument.Parse(json).RootElement.GetProperty(property).ToString();

    private static string WrongCode(string code) => ((int.Parse(code) + 1) % 1_000_000).ToString("D6");
}
