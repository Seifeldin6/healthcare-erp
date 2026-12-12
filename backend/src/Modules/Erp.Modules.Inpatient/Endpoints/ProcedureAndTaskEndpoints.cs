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
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Inpatient.Endpoints;

public sealed record RecordProcedureRequest(
    string ServiceCode, DateTimeOffset? PerformedAtUtc, Guid? PerformedByUserId, string? Notes,
    Guid? CorrectsRecordId, ClinicalCorrectionKind? CorrectionKind, string? CorrectionReason, Guid? Id = null);

public sealed record ProcedureResponse(
    Guid Id, Guid AdmissionId, string ServiceCode, Guid PerformedByUserId, DateTimeOffset PerformedAtUtc, string? Notes, Guid AuthorUserId,
    DateTimeOffset CreatedAtUtc, Guid? CorrectsRecordId, string? CorrectionKind, string? CorrectionReason, bool Superseded);

public sealed record RecordConsumableRequest(
    string ServiceCode, decimal Quantity, Guid? ProcedureRecordId, DateTimeOffset? UsedAtUtc,
    Guid? CorrectsRecordId, ClinicalCorrectionKind? CorrectionKind, string? CorrectionReason, Guid? Id = null);

public sealed record ConsumableResponse(
    Guid Id, Guid AdmissionId, string ServiceCode, decimal Quantity, Guid? ProcedureRecordId, DateTimeOffset UsedAtUtc, Guid AuthorUserId,
    DateTimeOffset CreatedAtUtc, Guid? CorrectsRecordId, string? CorrectionKind, string? CorrectionReason, bool Superseded);

public sealed record CreateWardTaskRequest(string Title, string? Details, DateTimeOffset? DueAtUtc, string? ShiftCode, Guid? Id = null);

public sealed record CancelWardTaskRequest(string Reason);

public sealed record WardTaskResponse(
    Guid Id, Guid AdmissionId, Guid WardId, string Title, string? Details, DateTimeOffset? DueAtUtc, string? ShiftCode, Guid CreatedByUserId,
    string Status, DateTimeOffset? CompletedAtUtc, Guid? CompletedByUserId, DateTimeOffset? CancelledAtUtc, string? CancelReason, DateTimeOffset CreatedAtUtc);

// Procedures and consumables used (each one chargeable item through the outbox, ChargeItemId = the record id, priced from
// the tenant's price list and recorded Unpriced at 0 without a price; a correction voids the corrected item), and the
// nursing tasks of an admission.
public static class ProcedureAndTaskEndpoints
{
    public static IEndpointRouteBuilder MapProcedureAndTaskEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inpatient/admissions/{admissionId:guid}");

        group.MapPost("/procedures", RecordProcedure).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("RecordInpatientProcedure").WithSummary("A doctor of the care team or a nurse records a procedure by its InpatientProcedure service code; it is charged on the admission's account. Accepts a client-generated id; a correction voids the corrected charge.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_NOT_OPEN", "CLINICAL_RECORD_NOT_FOUND", "USER_NOT_FOUND")
            .Produces<ProcedureResponse>(StatusCodes.Status201Created);
        group.MapGet("/procedures", ListProcedures).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListInpatientProcedures").WithSummary("Procedures of the admission (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<ProcedureResponse>>();
        group.MapPost("/consumables", RecordConsumable).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("RecordConsumableUsage").WithSummary("A doctor of the care team or a nurse records consumables used (Consumable service code and quantity, optionally for a procedure); charged with the quantity. Accepts a client-generated id; a correction voids the corrected charge.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_NOT_OPEN", "CLINICAL_RECORD_NOT_FOUND")
            .Produces<ConsumableResponse>(StatusCodes.Status201Created);
        group.MapGet("/consumables", ListConsumables).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListConsumableUsages").WithSummary("Consumables used on the admission (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<ConsumableResponse>>();

        group.MapPost("/tasks", CreateTask).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("CreateWardTask").WithSummary("A doctor of the care team or a nurse adds a task (title, details, due time, shift code). Accepts a client-generated id.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_NOT_OPEN")
            .Produces<WardTaskResponse>(StatusCodes.Status201Created);
        group.MapGet("/tasks", ListTasks).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListWardTasks").WithSummary("Tasks of the admission, open first by due time (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<WardTaskResponse>>();
        group.MapPost("/tasks/{taskId:guid}/complete", CompleteTask).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("CompleteWardTask").WithSummary("Marks a task done; completing a done task returns it unchanged.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "WARD_TASK_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<WardTaskResponse>();
        group.MapPost("/tasks/{taskId:guid}/cancel", CancelTask).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("CancelWardTask").WithSummary("Cancels an open task with a reason.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "WARD_TASK_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<WardTaskResponse>();
        return app;
    }

    private static async Task<IResult> RecordProcedure(
        Guid admissionId, RecordProcedureRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, IPriceListReader prices,
        PaymentOptions payments, IOptions<InpatientOptions> options, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForWriteAsync(admissionId, request.CorrectsRecordId is not null, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        if (request.Id is { } clientId && await db.Procedures.AsNoTracking().FirstOrDefaultAsync(p => p.Id == clientId && p.AdmissionId == admissionId, ct) is { } existing)
            return Results.Ok(ToResponse(existing, false));

        ProcedureRecord? corrected = null;
        if (request.CorrectsRecordId is { } target && (corrected = await db.Procedures.AsNoTracking().FirstOrDefaultAsync(p => p.Id == target && p.AdmissionId == admissionId, ct)) is null)
            return ClinicalEndpoints.RecordNotFound(http);

        var performer = request.PerformedByUserId ?? userId;
        if (performer != userId)
        {
            var account = await users.GetUserAccountAsync(performer, ct);
            if (account is null || !account.IsActive || account.TenantId != admission!.TenantId)
                return InpatientAccessGuard.NotFound(http, "The performing clinician is not a user of this tenant.", "USER_NOT_FOUND");
        }

        var now = DateTimeOffset.UtcNow;
        var record = ProcedureRecord.Record(request.Id, admission!, request.ServiceCode, performer, request.PerformedAtUtc ?? now, request.Notes, userId, guard.Role,
            guard.DeviceId, request.CorrectsRecordId, request.CorrectionKind, request.CorrectionReason, now);
        db.Procedures.Add(record);
        if (corrected is not null && !corrected.IsEnteredInError)
            db.AddIntegrationEvent(new ChargeableServiceVoidedIntegrationEvent(corrected.Id, ModuleNames.Inpatient, admission!.TenantId, ChargeVoidReasons.Corrected, userId, now));
        if (!record.IsEnteredInError)
            db.AddIntegrationEvent(await ItemAsync(prices, payments, admission!, ChargeableServiceTypes.InpatientProcedure, record.ServiceCode, 1m, record.Id, performer, record.PerformedAtUtc, ct));
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(ProcedureRecord), record.Id.ToString(),
            corrected is null ? "RecordInpatientProcedure" : "CorrectInpatientProcedure", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, record.ServiceCode, record.CorrectsRecordId }), record.CorrectionReason, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/procedures", ToResponse(record, false));
    }

    private static async Task<IResult> ListProcedures(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        var records = await db.Procedures.AsNoTracking().Where(p => p.AdmissionId == admissionId).OrderByDescending(p => p.PerformedAtUtc).Take(500).ToListAsync(ct);
        var superseded = records.Where(r => r.CorrectsRecordId is not null).Select(r => r.CorrectsRecordId!.Value).ToHashSet();
        await ClinicalEndpoints.AuditChartReadAsync(audit, userId, admission!, "Procedures", ct);
        return Results.Ok(records.Select(r => ToResponse(r, superseded.Contains(r.Id))).ToList());
    }

    private static async Task<IResult> RecordConsumable(
        Guid admissionId, RecordConsumableRequest request, InpatientAccessGuard guard, InpatientDbContext db, IPriceListReader prices,
        PaymentOptions payments, IOptions<InpatientOptions> options, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForWriteAsync(admissionId, request.CorrectsRecordId is not null, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        if (request.Id is { } clientId && await db.Consumables.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId && c.AdmissionId == admissionId, ct) is { } existing)
            return Results.Ok(ToResponse(existing, false));

        ConsumableUsage? corrected = null;
        if (request.CorrectsRecordId is { } target && (corrected = await db.Consumables.AsNoTracking().FirstOrDefaultAsync(c => c.Id == target && c.AdmissionId == admissionId, ct)) is null)
            return ClinicalEndpoints.RecordNotFound(http);
        if (request.ProcedureRecordId is { } procedureId && !await db.Procedures.AnyAsync(p => p.Id == procedureId && p.AdmissionId == admissionId, ct))
            return ClinicalEndpoints.RecordNotFound(http);

        var now = DateTimeOffset.UtcNow;
        var record = ConsumableUsage.Record(request.Id, admission!, request.ServiceCode, request.Quantity, request.ProcedureRecordId, request.UsedAtUtc ?? now, userId,
            guard.Role, guard.DeviceId, request.CorrectsRecordId, request.CorrectionKind, request.CorrectionReason, now);
        db.Consumables.Add(record);
        if (corrected is not null && !corrected.IsEnteredInError)
            db.AddIntegrationEvent(new ChargeableServiceVoidedIntegrationEvent(corrected.Id, ModuleNames.Inpatient, admission!.TenantId, ChargeVoidReasons.Corrected, userId, now));
        if (!record.IsEnteredInError)
            db.AddIntegrationEvent(await ItemAsync(prices, payments, admission!, ChargeableServiceTypes.Consumable, record.ServiceCode, record.Quantity, record.Id, userId, record.UsedAtUtc, ct));
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(ConsumableUsage), record.Id.ToString(),
            corrected is null ? "RecordConsumableUsage" : "CorrectConsumableUsage", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, record.ServiceCode, record.Quantity, record.CorrectsRecordId }), record.CorrectionReason, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/consumables", ToResponse(record, false));
    }

    private static async Task<IResult> ListConsumables(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        var records = await db.Consumables.AsNoTracking().Where(c => c.AdmissionId == admissionId).OrderByDescending(c => c.UsedAtUtc).Take(500).ToListAsync(ct);
        var superseded = records.Where(r => r.CorrectsRecordId is not null).Select(r => r.CorrectsRecordId!.Value).ToHashSet();
        await ClinicalEndpoints.AuditChartReadAsync(audit, userId, admission!, "Consumables", ct);
        return Results.Ok(records.Select(r => ToResponse(r, superseded.Contains(r.Id))).ToList());
    }

    private static async Task<IResult> CreateTask(
        Guid admissionId, CreateWardTaskRequest request, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForWriteAsync(admissionId, false, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        if (request.Id is { } clientId && await db.WardTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == clientId && t.AdmissionId == admissionId, ct) is { } existing)
            return Results.Ok(ToResponse(existing));

        var task = WardTask.Create(request.Id, admission!, request.Title, request.Details, request.DueAtUtc, request.ShiftCode, userId, DateTimeOffset.UtcNow);
        db.WardTasks.Add(task);
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(WardTask), task.Id.ToString(), "CreateWardTask", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id }), null, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/tasks", ToResponse(task));
    }

    private static async Task<IResult> ListTasks(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        var tasks = await db.WardTasks.AsNoTracking().Where(t => t.AdmissionId == admissionId)
            .OrderBy(t => t.Status).ThenBy(t => t.DueAtUtc).ThenBy(t => t.CreatedAt).Take(500).ToListAsync(ct);
        await ClinicalEndpoints.AuditChartReadAsync(audit, userId, admission!, "Tasks", ct);
        return Results.Ok(tasks.Select(ToResponse).ToList());
    }

    private static async Task<IResult> CompleteTask(
        Guid admissionId, Guid taskId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForWriteAsync(admissionId, true, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        var task = await db.WardTasks.FirstOrDefaultAsync(t => t.Id == taskId && t.AdmissionId == admissionId, ct);
        if (task is null)
            return TaskNotFound(http);

        var wasDone = task.Status == WardTaskStatus.Done;
        task.Complete(userId, DateTimeOffset.UtcNow);
        if (wasDone)
            return Results.Ok(ToResponse(task));
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(WardTask), task.Id.ToString(), "CompleteWardTask", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id }), null, ct);
        return Results.Ok(ToResponse(task));
    }

    private static async Task<IResult> CancelTask(
        Guid admissionId, Guid taskId, CancelWardTaskRequest request, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForWriteAsync(admissionId, true, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        var task = await db.WardTasks.FirstOrDefaultAsync(t => t.Id == taskId && t.AdmissionId == admissionId, ct);
        if (task is null)
            return TaskNotFound(http);

        task.Cancel(userId, request.Reason, DateTimeOffset.UtcNow);
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(WardTask), task.Id.ToString(), "CancelWardTask", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id }), request.Reason, ct);
        return Results.Ok(ToResponse(task));
    }

    private static async Task<ChargeableServiceRenderedIntegrationEvent> ItemAsync(
        IPriceListReader prices, PaymentOptions payments, Admission admission, string serviceType, string code, decimal quantity, Guid recordId, Guid performedBy,
        DateTimeOffset renderedAt, CancellationToken ct)
    {
        var quote = await prices.GetPriceAsync(new PriceQuery(admission.TenantId, admission.BranchId, serviceType, code, PayerId: admission.PayerId, AtUtc: renderedAt), ct);
        var unitPrice = quote?.UnitPrice ?? 0m;
        return new ChargeableServiceRenderedIntegrationEvent(
            serviceType,
            ModuleNames.Inpatient,
            recordId,
            admission.PatientId,
            admission.TenantId,
            admission.BranchId,
            performedBy,
            decimal.Round(unitPrice * quantity, 2),
            payments.Currency,
            InpatientCharges.OnAccountPaymentMethod,
            renderedAt,
            ContractVersion: ChargeableServiceContract.CurrentVersion,
            ChargeItemId: recordId,
            ServiceCode: quote?.Code ?? code,
            Description: quote?.Name ?? code,
            EncounterType: EncounterTypes.Inpatient,
            EncounterId: admission.Id,
            ServiceUnitType: ServiceUnitTypes.Ward,
            ServiceUnitId: admission.CurrentWardId,
            OrderedByUserId: admission.AttendingDoctorUserId,
            PayerId: admission.PayerId,
            Quantity: quantity,
            UnitPrice: unitPrice,
            ListUnitPrice: quote?.UnitPrice,
            PriceSource: quote is null ? ChargePriceSources.Unpriced : ChargePriceSources.PriceList,
            PriceListItemId: quote?.PriceListItemId,
            SettlementStatus: ChargeSettlementStatuses.OnAccount);
    }

    private static ProcedureResponse ToResponse(ProcedureRecord p, bool superseded)
        => new(p.Id, p.AdmissionId, p.ServiceCode, p.PerformedByUserId, p.PerformedAtUtc, p.Notes, p.AuthorUserId, p.CreatedAt, p.CorrectsRecordId,
            p.CorrectionKind?.ToString(), p.CorrectionReason, superseded);

    private static ConsumableResponse ToResponse(ConsumableUsage c, bool superseded)
        => new(c.Id, c.AdmissionId, c.ServiceCode, c.Quantity, c.ProcedureRecordId, c.UsedAtUtc, c.AuthorUserId, c.CreatedAt, c.CorrectsRecordId,
            c.CorrectionKind?.ToString(), c.CorrectionReason, superseded);

    private static WardTaskResponse ToResponse(WardTask t)
        => new(t.Id, t.AdmissionId, t.WardId, t.Title, t.Details, t.DueAtUtc, t.ShiftCode, t.CreatedByUserId, t.Status.ToString(), t.CompletedAtUtc,
            t.CompletedByUserId, t.CancelledAtUtc, t.CancelReason, t.CreatedAt);

    private static Microsoft.AspNetCore.Http.IResult TaskNotFound(HttpContext http)
        => InpatientAccessGuard.NotFound(http, "The task does not exist on this admission.", "WARD_TASK_NOT_FOUND");
}
