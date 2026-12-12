using System.Globalization;
using System.Text.Json;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Inpatient.Endpoints;

// Desk deposits on an admission (TenantAdmin, Reception) with gapless per-branch receipt numbers, and deposit refunds
// after discharge or cancellation, by the TenantAdmin or by Reception when the tenant's refund approval mode lets it.
// Both are serialized per admission (advisory lock), audited, and stored in the Accounting running bill through events.
public static class DepositEndpoints
{
    public static IEndpointRouteBuilder MapDepositEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inpatient");

        group.MapPost("/admissions/{admissionId:guid}/deposits", Record).RequireAuthorization(Policies.HospitalFrontDeskWrite).AllowWhenModuleReadOnly()
            .WithName("RecordAdmissionDeposit")
            .WithSummary("Records a desk deposit and returns its receipt number (DEP-, gapless per branch). Offline devices send provisionalReceiptReference and a client-generated id.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "INVALID_STATUS_TRANSITION", "INVALID_AMOUNT", "DUPLICATE_RESOURCE")
            .Produces<DepositResponse>(StatusCodes.Status201Created).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/admissions/{admissionId:guid}/deposits", List).RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("ListAdmissionDeposits").WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<AdmissionDepositsResponse>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/admissions/{admissionId:guid}/deposit-refunds", Refund).RequireAuthorization(Policies.HospitalFrontDeskWrite).AllowWhenModuleReadOnly()
            .WithName("RefundAdmissionDeposit")
            .WithSummary("Refunds deposit money after discharge or cancellation, at most the remaining balance minus the unpaid on-account charges of the running bill (overrideUnpaidCharges with a reason: TenantAdmin only, audited). TenantAdmin; Reception only in the ReceptionAllowed refund approval mode.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "DEPOSIT_REFUND_NOT_ALLOWED", "DEPOSIT_REFUND_EXCEEDS_BALANCE", "DEPOSIT_REFUND_UNPAID_CHARGES", "INVALID_AMOUNT", "DUPLICATE_RESOURCE")
            .Produces<DepositRefundResponse>(StatusCodes.Status201Created).Produces<ErrorResponse>(StatusCodes.Status403Forbidden).Produces<ErrorResponse>(StatusCodes.Status404NotFound).Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/deposits/{depositId:guid}/receipt", Receipt).RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("GetAdmissionDepositReceipt").WithErrorCodes("DEPOSIT_NOT_FOUND")
            .Produces<PrintableDocument>(StatusCodes.Status200OK).Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/deposits/{depositId:guid}/receipt.pdf", ReceiptPdf).RequireAuthorization(Policies.HospitalFrontDeskWrite)
            .WithName("GetAdmissionDepositReceiptPdf").WithErrorCodes("DEPOSIT_NOT_FOUND")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf").Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> Record(
        Guid admissionId, RecordDepositRequest request, InpatientAccessGuard guard, InpatientDbContext db, PaymentOptions payments,
        ICashDrawerDirectory cashDrawers, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        if (request.Id is { } clientId && await db.Deposits.AnyAsync(d => d.Id == clientId, ct))
            return InpatientAccessGuard.Conflict(http, "A deposit with this id already exists.", "DUPLICATE_RESOURCE");

        AdmissionDeposit deposit;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await InpatientLocks.LockAdmissionAsync(db, admissionId, ct);
            var admission = await db.Admissions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct);
            if (admission is null)
                return AdmissionEndpoints.AdmissionNotFound(http);
            if (admission.Status == AdmissionStatus.Cancelled)
                return InpatientAccessGuard.Conflict(http, "A cancelled admission takes no deposit.", "INVALID_STATUS_TRANSITION");

            var receipt = await InpatientSequences.NextDepositReceiptAsync(db, admission.BranchId, ct);
            var shiftId = await cashDrawers.GetOpenShiftIdAsync(userId, admission.BranchId, ct);
            deposit = AdmissionDeposit.Record(request.Id, admission, request.Amount, payments.Currency, request.Method, receipt, request.ProvisionalReceiptReference, shiftId, userId, DateTimeOffset.UtcNow);
            db.Deposits.Add(deposit);
            db.AddIntegrationEvent(RecordedEvent(deposit));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await dispatcher.FlushPendingAsync(ct);
        await AuditDepositAsync(audit, deposit, ct);
        return Results.Created($"/api/v1/inpatient/deposits/{deposit.Id}/receipt", ToResponse(deposit));
    }

    private static async Task<IResult> List(Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return InpatientAccessGuard.NoTenant(http);
        if (!await db.Admissions.AnyAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct))
            return AdmissionEndpoints.AdmissionNotFound(http);

        var deposits = await db.Deposits.AsNoTracking().Where(d => d.AdmissionId == admissionId).OrderBy(d => d.ReceivedAtUtc).ToListAsync(ct);
        var refunds = await db.DepositRefunds.AsNoTracking().Where(r => r.AdmissionId == admissionId).OrderBy(r => r.RefundedAtUtc).ToListAsync(ct);
        var deposited = deposits.Sum(d => d.Amount);
        var refunded = refunds.Sum(r => r.Amount);
        return Results.Ok(new AdmissionDepositsResponse(admissionId, deposits.Select(ToResponse).ToList(), refunds.Select(ToResponse).ToList(), deposited, refunded, deposited - refunded));
    }

    private static async Task<IResult> Refund(
        Guid admissionId, RefundDepositRequest request, InpatientAccessGuard guard, InpatientDbContext db, PaymentOptions payments,
        IRefundApprovalPolicyReader refundPolicy, IRunningBillReader runningBill, ICashDrawerDirectory cashDrawers, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        if (guard.IsReception && !await refundPolicy.CanReceptionRefundWithoutApprovalAsync(tenantId, ct))
            return InpatientAccessGuard.Forbidden(http, "The tenant's refund approval mode lets only the TenantAdmin refund deposits.");
        if (request.Id is { } clientId && await db.DepositRefunds.AnyAsync(r => r.Id == clientId, ct))
            return InpatientAccessGuard.Conflict(http, "A deposit refund with this id already exists.", "DUPLICATE_RESOURCE");

        AdmissionDepositRefund refund;
        var unpaidCharges = 0m;
        var overrode = false;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await InpatientLocks.LockAdmissionAsync(db, admissionId, ct);
            var admission = await db.Admissions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct);
            if (admission is null)
                return AdmissionEndpoints.AdmissionNotFound(http);
            if (admission.Status is not (AdmissionStatus.Discharged or AdmissionStatus.Cancelled))
                return InpatientAccessGuard.Conflict(http, "Deposits are refunded only after discharge or cancellation.", "DEPOSIT_REFUND_NOT_ALLOWED");

            var deposited = await db.Deposits.Where(d => d.AdmissionId == admissionId).SumAsync(d => (decimal?)d.Amount, ct) ?? 0m;
            var refunded = await db.DepositRefunds.Where(r => r.AdmissionId == admissionId).SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
            if (request.Amount > deposited - refunded)
                return InpatientAccessGuard.Conflict(http, $"The refund is larger than the remaining deposit balance ({deposited - refunded:0.00}).", "DEPOSIT_REFUND_EXCEEDS_BALANCE");

            // The deposit is deducted from the final invoice: only what is left after the unpaid on-account charges goes
            // back, unless the TenantAdmin overrides it with a reason (audited). Discharge itself is never blocked.
            unpaidCharges = await runningBill.GetUnpaidOnAccountTotalAsync(tenantId, EncounterTypes.Inpatient, admissionId, ct);
            var refundable = Math.Max(0m, deposited - refunded - unpaidCharges);
            if (request.Amount > refundable)
            {
                if (!request.OverrideUnpaidCharges)
                    return InpatientAccessGuard.Conflict(http, $"Unpaid charges ({unpaidCharges:0.00}) are on the running bill; at most {refundable:0.00} can be refunded.", "DEPOSIT_REFUND_UNPAID_CHARGES");
                if (!guard.IsTenantAdmin)
                    return InpatientAccessGuard.Forbidden(http, "Only the TenantAdmin can refund a deposit over unpaid charges.");
                overrode = true;
            }

            var shiftId = await cashDrawers.GetOpenShiftIdAsync(userId, admission.BranchId, ct);
            refund = AdmissionDepositRefund.Record(request.Id, admission, request.Amount, payments.Currency, request.Method, request.Reason, shiftId, userId, DateTimeOffset.UtcNow);
            db.DepositRefunds.Add(refund);
            db.AddIntegrationEvent(new PatientDepositRefundedIntegrationEvent(
                refund.Id, refund.TenantId, refund.BranchId, refund.PatientId, refund.AdmissionId, refund.Amount, refund.Currency, refund.Method.ToString(), userId, refund.RefundedAtUtc));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(AdmissionDepositRefund), refund.Id.ToString(), "RefundAdmissionDeposit", null,
            JsonSerializer.Serialize(new { refund.AdmissionId, refund.Amount, refund.Currency, Method = refund.Method.ToString(), UnpaidCharges = unpaidCharges, OverrideUnpaidCharges = overrode }), request.Reason, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/deposits", ToResponse(refund));
    }

    private static async Task<IResult> Receipt(Guid depositId, int? columns, InpatientAccessGuard guard, InpatientDbContext db, IBranchDirectory branches, IUserLookupService users, HttpContext http, CancellationToken ct)
    {
        var document = await BuildReceiptAsync(depositId, PrintableDocumentBuilder.ClampColumns(columns), guard, db, branches, users, ct);
        return document is null ? DepositNotFound(http) : Results.Ok(document);
    }

    private static async Task<IResult> ReceiptPdf(Guid depositId, InpatientAccessGuard guard, InpatientDbContext db, IBranchDirectory branches, IUserLookupService users, HttpContext http, CancellationToken ct)
    {
        var document = await BuildReceiptAsync(depositId, PrintableDocumentBuilder.DefaultThermalColumns, guard, db, branches, users, ct);
        return document is null
            ? DepositNotFound(http)
            : Results.File(SimplePdfWriter.Render(document), SimplePdfWriter.ContentType, $"deposit-{document.DocumentNumber}.pdf");
    }

    private static async Task<PrintableDocument?> BuildReceiptAsync(Guid depositId, int columns, InpatientAccessGuard guard, InpatientDbContext db, IBranchDirectory branches, IUserLookupService users, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId)
            return null;
        var deposit = await db.Deposits.AsNoTracking().FirstOrDefaultAsync(d => d.Id == depositId && d.TenantId == tenantId, ct);
        if (deposit is null)
            return null;
        var admissionNumber = await db.Admissions.AsNoTracking().Where(a => a.Id == deposit.AdmissionId).Select(a => a.AdmissionNumber).FirstAsync(ct);
        var branch = await branches.GetBranchAsync(deposit.BranchId, ct);
        var patient = (await users.GetPatientNamesByIdsAsync([deposit.PatientId], ct)).GetValueOrDefault(deposit.PatientId);
        var fields = new List<PrintField>
        {
            new("Patient", patient ?? "-"),
            new("Admission", admissionNumber),
            new("Amount", $"{deposit.Amount.ToString("0.00", CultureInfo.InvariantCulture)} {deposit.Currency}"),
            new("Method", deposit.Method.ToString()),
            new("Received", deposit.ReceivedAtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture))
        };
        if (deposit.ProvisionalReceiptReference is { } provisional)
            fields.Add(new PrintField("Provisional reference", provisional));
        return PrintableDocumentBuilder.Create(
            "DepositReceipt", deposit.ReceiptNumber, "Admission deposit receipt", deposit.ReceivedAtUtc,
            branch?.Name ?? "-", null, null, [new PrintSection(null, fields)], "Deposits are settled on the final invoice.", columns);
    }

    public static PatientDepositRecordedIntegrationEvent RecordedEvent(AdmissionDeposit d)
        => new(d.Id, d.TenantId, d.BranchId, d.PatientId, d.AdmissionId, d.Amount, d.Currency, d.Method.ToString(), d.ReceiptNumber, d.ReceivedByUserId, d.ReceivedAtUtc);

    public static Task AuditDepositAsync(IAuditLogService audit, AdmissionDeposit d, CancellationToken ct)
        => audit.LogAsync(d.ReceivedByUserId, d.TenantId, ModuleNames.Inpatient, nameof(AdmissionDeposit), d.Id.ToString(), "RecordAdmissionDeposit", null,
            JsonSerializer.Serialize(new { d.AdmissionId, d.Amount, d.Currency, Method = d.Method.ToString(), d.ReceiptNumber, d.ProvisionalReceiptReference }), null, ct);

    public static DepositResponse ToResponse(AdmissionDeposit d)
        => new(d.Id, d.AdmissionId, d.Amount, d.Currency, d.Method.ToString(), d.ReceiptNumber, d.ProvisionalReceiptReference, d.ReceivedByUserId, d.ReceivedAtUtc);

    private static DepositRefundResponse ToResponse(AdmissionDepositRefund r)
        => new(r.Id, r.AdmissionId, r.Amount, r.Currency, r.Method.ToString(), r.Reason, r.RefundedByUserId, r.RefundedAtUtc);

    private static IResult DepositNotFound(HttpContext http)
        => InpatientAccessGuard.NotFound(http, "The deposit could not be found.", "DEPOSIT_NOT_FOUND");
}
