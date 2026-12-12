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

// Inpatient clinical chart, part 1 and 2 of task 18: vitals with the NEWS2 early warning score and escalation alerts,
// medication orders, the medication administration record with derived due and overdue doses, and duplicate-dose
// protection. Records are append-only (a database trigger refuses UPDATE and DELETE on vitals and administrations); a
// correction is a new record naming the one it corrects. Every write on an open admission finishes care already started,
// so it stays allowed while the module is read-only. Every chart read is audited.
public static class ClinicalEndpoints
{
    public static IEndpointRouteBuilder MapClinicalEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inpatient/admissions/{admissionId:guid}");

        group.MapPost("/vitals", RecordVitals).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("RecordInpatientVitals")
            .WithSummary("Records a set of vital signs (Nurse, or a Doctor of the care team). A complete set of an adult (16 or older) not excluded by the attending doctor is scored with NEWS2 and may open an early warning alert. Accepts a client-generated id; a correction names correctsRecordId.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_NOT_OPEN", "CLINICAL_RECORD_NOT_FOUND")
            .Produces<VitalSignsResponse>(StatusCodes.Status201Created);

        group.MapGet("/vitals", ListVitals).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListInpatientVitals").WithSummary("Vital signs of the admission, newest first (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<VitalSignsResponse>>();

        group.MapGet("/early-warning-alerts", ListAlerts).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListEarlyWarningAlerts").WithSummary("Early warning alerts of the admission, newest first (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<EarlyWarningAlertResponse>>();

        group.MapPost("/early-warning-alerts/{alertId:guid}/acknowledge", AcknowledgeAlert).RequireAuthorization(Policies.HospitalClinicalWrite).AllowWhenModuleReadOnly()
            .WithName("AcknowledgeEarlyWarningAlert").WithSummary("A doctor of the care team acknowledges an early warning alert with an optional response note.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "EARLY_WARNING_ALERT_NOT_FOUND", "ALERT_ALREADY_ACKNOWLEDGED", "CONCURRENCY_CONFLICT")
            .Produces<EarlyWarningAlertResponse>();

        group.MapPut("/early-warning-exclusion", SetExclusion).RequireAuthorization(Policies.HospitalClinicalWrite).AllowWhenModuleReadOnly()
            .WithName("SetEarlyWarningExclusion").WithSummary("The attending doctor excludes the admission from early warning scoring (reason required, for example pregnancy or end-of-life care) or includes it again (reason null).")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost("/medication-orders", CreateOrder).RequireAuthorization(Policies.HospitalClinicalWrite).AllowWhenModuleReadOnly()
            .WithName("CreateMedicationOrder").WithSummary("A doctor of the care team orders a medicine (scheduled times or interval, PRN with limits, or once). An order is never edited: replacesOrderId discontinues the old order in the same transaction. Accepts a client-generated id.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_NOT_OPEN", "MEDICATION_ORDER_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<MedicationOrderResponse>(StatusCodes.Status201Created);

        group.MapGet("/medication-orders", ListOrders).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListMedicationOrders").WithSummary("Medication orders of the admission (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<MedicationOrderResponse>>();

        group.MapPost("/medication-orders/{orderId:guid}/discontinue", DiscontinueOrder).RequireAuthorization(Policies.HospitalClinicalWrite).AllowWhenModuleReadOnly()
            .WithName("DiscontinueMedicationOrder").WithSummary("A doctor of the care team discontinues an order with a reason.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "MEDICATION_ORDER_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<MedicationOrderResponse>();

        group.MapGet("/medication-schedule", Schedule).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("GetMedicationSchedule").WithSummary("Scheduled doses between fromUtc and toUtc (default 12 hours back to 24 hours ahead, at most 7 days) with their derived status (Upcoming, Due, Overdue, Given, Held, Refused, NotAvailable) in the tenant time zone, and the active PRN orders (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "VALIDATION_ERROR")
            .Produces<MedicationScheduleResponse>();

        group.MapPost("/medication-administrations", RecordAdministration).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("RecordMedicationAdministration").WithSummary("Records an administration (Nurse, or a Doctor of the care team). Online, a second Given for a dose, a PRN dose before its minimum interval or above its 24-hour maximum is refused unless acknowledgeDuplicate with a reason; a record with recordedOffline is always stored and flagged for review. High-alert orders need a witness. A Given dose of an order with a priceListCode is charged.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_NOT_OPEN", "MEDICATION_ORDER_NOT_FOUND", "MEDICATION_ORDER_NOT_ACTIVE", "DOSE_NOT_SCHEDULED",
                "DOSE_ALREADY_GIVEN", "PRN_INTERVAL_NOT_REACHED", "PRN_MAX_DOSES_REACHED", "WITNESS_REQUIRED", "CLINICAL_RECORD_NOT_FOUND")
            .Produces<MedicationAdministrationResponse>(StatusCodes.Status201Created);

        group.MapGet("/medication-administrations", ListAdministrations).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListMedicationAdministrations").WithSummary("Medication administration record of the admission, newest first (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<MedicationAdministrationResponse>>();

        group.MapGet("/medication-safety-flags", ListFlags).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListMedicationSafetyFlags").WithSummary("Possible duplicate doses and other medication safety flags of the admission (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<MedicationSafetyFlagResponse>>();

        group.MapPost("/medication-safety-flags/{flagId:guid}/review", ReviewFlag).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("ReviewMedicationSafetyFlag").WithSummary("A doctor of the care team or a nurse closes a safety flag with an outcome note.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "SAFETY_FLAG_NOT_FOUND", "SAFETY_FLAG_ALREADY_REVIEWED", "CONCURRENCY_CONFLICT")
            .Produces<MedicationSafetyFlagResponse>();

        return app;
    }

    private static async Task<IResult> RecordVitals(
        Guid admissionId, RecordVitalsRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IOptions<InpatientOptions> options, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForWriteAsync(admissionId, request.CorrectsRecordId is not null, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        if (request.Id is { } clientId && await db.VitalSigns.AsNoTracking().FirstOrDefaultAsync(v => v.Id == clientId && v.AdmissionId == admissionId, ct) is { } existing)
            return Results.Ok(ClinicalViews.ToResponse(existing, false, null, null));

        if (request.CorrectsRecordId is { } target && !await db.VitalSigns.AnyAsync(v => v.Id == target && v.AdmissionId == admissionId, ct))
            return RecordNotFound(http);

        var now = DateTimeOffset.UtcNow;
        var values = new VitalSignsValues(request.RespirationRate, request.SpO2, request.SpO2Scale ?? SpO2Scale.Scale1, request.OnOxygen,
            request.OxygenFlowLitresPerMinute, request.OxygenDevice, request.SystolicPressure, request.DiastolicPressure, request.Pulse,
            request.Consciousness, request.TemperatureCelsius, request.PainScore, request.BloodGlucose, request.WeightKg);
        var record = VitalSignsRecord.Record(request.Id, admission!, values, request.TakenAtUtc ?? now, userId, guard.Role, guard.DeviceId,
            request.RecordedOnDeviceAtUtc, request.CorrectsRecordId, request.CorrectionKind, request.CorrectionReason, now);

        EarlyWarningResult? result = null;
        if (record.IsEnteredInError)
            record.NotScored("EnteredInError");
        else if (admission!.EarlyWarningExclusionReason is not null)
            record.NotScored("ExcludedByDoctor");
        else if (!await IsAdultAsync(users, admission, options.Value, now, ct))
            record.NotScored("UnderMinimumAge");
        else if ((result = EarlyWarningScoring.Score(values)) is null)
            record.NotScored("IncompleteSet");
        else
            record.ApplyScore(result);

        EarlyWarningAlert? alert = null;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.VitalSigns.Add(record);
            if (result is not null && EarlyWarningScoring.Escalates(result.Band))
            {
                // One alert stream per admission: concurrent sets never open two alerts for the same rise.
                await InpatientLocks.LockAdmissionAsync(db, admissionId, ct);
                var last = await db.EarlyWarningAlerts.AsNoTracking().Where(a => a.AdmissionId == admissionId)
                    .OrderByDescending(a => a.OpenedAtUtc).FirstOrDefaultAsync(ct);
                if (last is null || result.Band > last.Band || now - last.OpenedAtUtc >= TimeSpan.FromMinutes(options.Value.EwsRenotifyMinutes))
                {
                    alert = EarlyWarningAlert.Open(admission!, record, result, now);
                    db.EarlyWarningAlerts.Add(alert);
                    db.AddIntegrationEvent(new EarlyWarningEscalatedIntegrationEvent(
                        alert.Id, admission!.Id, admission.AdmissionNumber, admission.TenantId, admission.CurrentWardId, alert.Band.ToString(),
                        AlertRecipients(admission), now));
                }
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(VitalSignsRecord), record.Id.ToString(),
            record.CorrectsRecordId is null ? "RecordVitalSigns" : "CorrectVitalSigns", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, record.CorrectsRecordId, Scored = result is not null, AlertId = alert?.Id }),
            record.CorrectionReason, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/vitals", ClinicalViews.ToResponse(record, false, alert?.Id, result));
    }

    private static async Task<IResult> ListVitals(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var records = await db.VitalSigns.AsNoTracking().Where(v => v.AdmissionId == admissionId)
            .OrderByDescending(v => v.TakenAtUtc).ThenByDescending(v => v.CreatedAt).Take(500).ToListAsync(ct);
        var superseded = records.Where(r => r.CorrectsRecordId is not null).Select(r => r.CorrectsRecordId!.Value).ToHashSet();
        var alerts = await db.EarlyWarningAlerts.AsNoTracking().Where(a => a.AdmissionId == admissionId)
            .Select(a => new { a.VitalSignsRecordId, a.Id }).ToListAsync(ct);
        var alertByRecord = alerts.ToDictionary(a => a.VitalSignsRecordId, a => a.Id);

        await AuditChartReadAsync(audit, userId, admission!, "Vitals", ct);
        return Results.Ok(records.Select(r => ClinicalViews.ToResponse(r, superseded.Contains(r.Id), alertByRecord.TryGetValue(r.Id, out var a) ? a : null, null)).ToList());
    }

    private static async Task<IResult> ListAlerts(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var alerts = await db.EarlyWarningAlerts.AsNoTracking().Where(a => a.AdmissionId == admissionId).OrderByDescending(a => a.OpenedAtUtc).Take(500).ToListAsync(ct);
        await AuditChartReadAsync(audit, userId, admission!, "EarlyWarningAlerts", ct);
        return Results.Ok(alerts.Select(ClinicalViews.ToResponse).ToList());
    }

    private static async Task<IResult> AcknowledgeAlert(
        Guid admissionId, Guid alertId, AcknowledgeAlertRequest request, InpatientAccessGuard guard, InpatientDbContext db,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAdmissionAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionEndpoints.AdmissionNotFound(http);
        if (!InpatientCareAccess.CanOrder(admission, guard, userId))
            return InpatientAccessGuard.Forbidden(http, "Only a doctor of the admission's care team acknowledges its early warning alerts.");

        var alert = await db.EarlyWarningAlerts.FirstOrDefaultAsync(a => a.Id == alertId && a.AdmissionId == admissionId, ct);
        if (alert is null)
            return InpatientAccessGuard.NotFound(http, "The early warning alert could not be found.", "EARLY_WARNING_ALERT_NOT_FOUND");

        var now = DateTimeOffset.UtcNow;
        alert.Acknowledge(userId, request.ResponseNote, now);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(EarlyWarningAlert), alert.Id.ToString(), "AcknowledgeEarlyWarningAlert", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, Band = alert.Band.ToString(), MinutesToAcknowledge = (int)(now - alert.OpenedAtUtc).TotalMinutes }), null, ct);
        return Results.Ok(ClinicalViews.ToResponse(alert));
    }

    private static async Task<IResult> SetExclusion(
        Guid admissionId, EarlyWarningExclusionRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAdmissionAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionEndpoints.AdmissionNotFound(http);
        if (!guard.IsDoctor || admission.AttendingDoctorUserId != userId)
            return InpatientAccessGuard.Forbidden(http, "Only the attending doctor excludes an admission from early warning scoring.");

        admission.SetEarlyWarningExclusion(request.Reason, userId, DateTimeOffset.UtcNow);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "ChangeEarlyWarningExclusion", null,
            JsonSerializer.Serialize(new { admission.PatientId, Excluded = admission.EarlyWarningExclusionReason is not null }), admission.EarlyWarningExclusionReason, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> CreateOrder(
        Guid admissionId, CreateMedicationOrderRequest request, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAdmissionAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionEndpoints.AdmissionNotFound(http);
        if (!InpatientCareAccess.CanOrder(admission, guard, userId))
            return InpatientAccessGuard.Forbidden(http, "Only a doctor of the admission's care team orders medication.");
        if (request.Id is { } clientId && await db.MedicationOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == clientId && o.AdmissionId == admissionId, ct) is { } existing)
            return Results.Ok(ClinicalViews.ToResponse(existing));
        if (!admission.IsOpen)
            return AdmissionNotOpen(http);

        var now = DateTimeOffset.UtcNow;
        MedicationOrder? replaced = null;
        if (request.ReplacesOrderId is { } replacesId)
        {
            replaced = await db.MedicationOrders.FirstOrDefaultAsync(o => o.Id == replacesId && o.AdmissionId == admissionId, ct);
            if (replaced is null)
                return OrderNotFound(http);
            replaced.Discontinue(userId, "Replaced by a new order", now);
        }

        var times = (request.TimesOfDay ?? []).Select(TimeOnly.Parse).ToList();
        var order = MedicationOrder.Create(request.Id, admission, request.DrugName, request.DrugCatalogCode, request.DoseAmount, request.DoseUnit, request.Route,
            request.ScheduleType, times, request.IntervalHours, request.PrnMinIntervalMinutes, request.PrnMaxDosesPer24Hours, request.StartAtUtc ?? now,
            request.EndAtUtc, request.Instructions, request.IsHighAlert, request.IsTimeCritical, request.PriceListCode, replaced?.Id, userId, now);
        db.MedicationOrders.Add(order);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;

        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(MedicationOrder), order.Id.ToString(), "CreateMedicationOrder", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, ReplacesOrderId = replaced?.Id, ScheduleType = order.ScheduleType.ToString(), order.IsHighAlert }), null, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/medication-orders", ClinicalViews.ToResponse(order));
    }

    private static async Task<IResult> ListOrders(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var orders = await db.MedicationOrders.AsNoTracking().Where(o => o.AdmissionId == admissionId).OrderByDescending(o => o.CreatedAt).ToListAsync(ct);
        await AuditChartReadAsync(audit, userId, admission!, "MedicationOrders", ct);
        return Results.Ok(orders.Select(ClinicalViews.ToResponse).ToList());
    }

    private static async Task<IResult> DiscontinueOrder(
        Guid admissionId, Guid orderId, DiscontinueOrderRequest request, InpatientAccessGuard guard, InpatientDbContext db,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return InpatientAccessGuard.NoTenant(http);
        var admission = await LoadAdmissionAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return AdmissionEndpoints.AdmissionNotFound(http);
        if (!InpatientCareAccess.CanOrder(admission, guard, userId))
            return InpatientAccessGuard.Forbidden(http, "Only a doctor of the admission's care team discontinues medication.");
        var order = await db.MedicationOrders.FirstOrDefaultAsync(o => o.Id == orderId && o.AdmissionId == admissionId, ct);
        if (order is null)
            return OrderNotFound(http);

        order.Discontinue(userId, request.Reason, DateTimeOffset.UtcNow);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(MedicationOrder), order.Id.ToString(), "DiscontinueMedicationOrder", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id }), request.Reason, ct);
        return Results.Ok(ClinicalViews.ToResponse(order));
    }

    private static async Task<IResult> Schedule(
        Guid admissionId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, InpatientAccessGuard guard, InpatientDbContext db,
        IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var now = DateTimeOffset.UtcNow;
        var from = (fromUtc ?? now.AddHours(-12)).ToUniversalTime();
        var to = (toUtc ?? now.AddHours(24)).ToUniversalTime();
        if (to <= from || to - from > TimeSpan.FromDays(7))
            return InpatientAccessGuard.BadRequest(http, "toUtc must be after fromUtc and at most 7 days later.", "VALIDATION_ERROR");

        var zone = options.Value.ResolveTimeZone();
        var orders = await db.MedicationOrders.AsNoTracking().Where(o => o.AdmissionId == admissionId).ToListAsync(ct);
        var administrations = await db.MedicationAdministrations.AsNoTracking().Where(a => a.AdmissionId == admissionId && a.DoseId != null).ToListAsync(ct);
        var effective = Effective(administrations).Where(a => a.DoseId is not null)
            .GroupBy(a => a.DoseId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.CountsAsGiven).ThenByDescending(a => a.CreatedAt).First());

        var doses = new List<MedicationDoseResponse>();
        foreach (var order in orders.Where(o => o.ScheduleType != MedicationScheduleType.Prn))
        {
            foreach (var dose in MedicationSchedule.Doses(order, from, to, zone))
            {
                var latest = effective.GetValueOrDefault(dose.DoseId);
                var status = MedicationSchedule.Status(dose.ScheduledForUtc, latest, order.IsTimeCritical, options.Value, now);
                doses.Add(new MedicationDoseResponse(dose.DoseId, order.Id, order.DrugName, order.DoseAmount, order.DoseUnit, order.Route.ToString(),
                    order.IsHighAlert, order.IsTimeCritical, dose.ScheduledForUtc, status.ToString(), latest?.Id));
            }
        }

        var prn = orders.Where(o => o.ScheduleType == MedicationScheduleType.Prn && o.Status == MedicationOrderStatus.Active).Select(ClinicalViews.ToResponse).ToList();
        await AuditChartReadAsync(audit, userId, admission!, "MedicationSchedule", ct);
        return Results.Ok(new MedicationScheduleResponse(admissionId, from, to, doses.OrderBy(d => d.ScheduledForUtc).ToList(), prn));
    }

    private static async Task<IResult> RecordAdministration(
        Guid admissionId, RecordAdministrationRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users,
        IPriceListReader prices, PaymentOptions payments, IOptions<InpatientOptions> options, IAuditLogService audit, IIntegrationEventDispatcher dispatcher,
        HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForWriteAsync(admissionId, request.CorrectsRecordId is not null, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        if (request.Id is { } clientId &&
            await db.MedicationAdministrations.AsNoTracking().FirstOrDefaultAsync(a => a.Id == clientId && a.AdmissionId == admissionId, ct) is { } existing)
            return Results.Ok(ClinicalViews.ToResponse(existing, false, null));

        var order = await db.MedicationOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == request.MedicationOrderId && o.AdmissionId == admissionId, ct);
        if (order is null)
            return OrderNotFound(http);

        var now = DateTimeOffset.UtcNow;
        var administeredAt = (request.AdministeredAtUtc ?? now).ToUniversalTime();
        var zone = options.Value.ResolveTimeZone();
        var isCorrection = request.CorrectsRecordId is not null;

        Guid? doseId = null;
        DateTimeOffset? scheduledFor = null;
        if (order.ScheduleType == MedicationScheduleType.Prn)
        {
            if (order.Status != MedicationOrderStatus.Active && !request.RecordedOffline && !isCorrection)
                return InpatientAccessGuard.Conflict(http, "The PRN order is discontinued.", "MEDICATION_ORDER_NOT_ACTIVE");
        }
        else
        {
            if (request.ScheduledForUtc is not { } scheduled || MedicationSchedule.FindDose(order, scheduled, zone) is not { } dose)
                return InpatientAccessGuard.BadRequest(http, "scheduledForUtc must name a scheduled dose of the order.", "DOSE_NOT_SCHEDULED");
            scheduledFor = dose.ScheduledForUtc;
            doseId = dose.DoseId;
        }

        var given = request.Outcome == AdministrationOutcome.Given && request.CorrectionKind != ClinicalCorrectionKind.EnteredInError;
        var flagKinds = new List<string>();
        if (given && order.IsHighAlert)
        {
            var witnessError = await WitnessErrorAsync(users, request.WitnessUserId, userId, admission!.TenantId, ct);
            if (witnessError is not null)
            {
                if (!request.RecordedOffline)
                    return InpatientAccessGuard.BadRequest(http, witnessError, "WITNESS_REQUIRED");
                flagKinds.Add("WITNESS_MISSING");
            }
        }

        MedicationAdministration record;
        MedicationSafetyFlag? flag = null;
        string? violation = null;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await InpatientLocks.LockMedicationOrderAsync(db, order.Id, ct);

            var history = await db.MedicationAdministrations.AsNoTracking().Where(a => a.MedicationOrderId == order.Id).ToListAsync(ct);
            MedicationAdministration? corrected = null;
            if (request.CorrectsRecordId is { } target)
            {
                corrected = history.FirstOrDefault(a => a.Id == target);
                if (corrected is null)
                    return RecordNotFound(http);
            }

            if (given)
            {
                var counted = Effective(history).Where(a => a.CountsAsGiven && a.Id != corrected?.Id).ToList();
                violation = DuplicateViolation(order, counted, doseId, administeredAt);
            }

            var possibleDuplicate = false;
            var acknowledged = false;
            if (violation is not null)
            {
                if (request.RecordedOffline)
                {
                    possibleDuplicate = true;
                    flagKinds.Insert(0, violation);
                }
                else if (request.AcknowledgeDuplicate && !string.IsNullOrWhiteSpace(request.DuplicateReason))
                {
                    acknowledged = true;
                }
                else
                {
                    return InpatientAccessGuard.Conflict(http, ViolationMessage(violation), violation);
                }
            }

            record = MedicationAdministration.Record(request.Id, admission!, order, doseId, scheduledFor, request.Outcome, request.OutcomeReason,
                request.AmountGiven, request.Unit, request.Route, request.Site, administeredAt, request.PatientIdScanned, request.MedicationScanned,
                request.WitnessUserId, request.RecordedOffline, possibleDuplicate, acknowledged, request.DuplicateReason, userId, guard.Role, guard.DeviceId,
                request.CorrectsRecordId, request.CorrectionKind, request.CorrectionReason, now);
            db.MedicationAdministrations.Add(record);

            if (flagKinds.Count > 0)
            {
                flag = MedicationSafetyFlag.Raise(record, string.Join(',', flagKinds), now);
                db.MedicationSafetyFlags.Add(flag);
                db.AddIntegrationEvent(new MedicationDuplicateFlaggedIntegrationEvent(
                    flag.Id, admission!.Id, admission.AdmissionNumber, admission.TenantId, admission.CurrentWardId, AlertRecipients(admission, doctorsOnlyAttending: true), now));
            }

            if (order.PriceListCode is not null)
            {
                if (corrected is not null && corrected.CountsAsGiven)
                    db.AddIntegrationEvent(new ChargeableServiceVoidedIntegrationEvent(corrected.Id, ModuleNames.Inpatient, admission!.TenantId, ChargeVoidReasons.Corrected, userId, now));
                if (given)
                    db.AddIntegrationEvent(await MedicationItemAsync(prices, payments, admission!, order, record, ct));
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return InpatientAccessGuard.Conflict(http, "The record was changed by another request. Reload it and try again.", "CONCURRENCY_CONFLICT");
        }

        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(MedicationAdministration), record.Id.ToString(),
            isCorrection ? "CorrectMedicationAdministration" : "RecordMedicationAdministration", null,
            JsonSerializer.Serialize(new
            {
                admission.PatientId, AdmissionId = admission.Id, OrderId = order.Id, Outcome = record.Outcome.ToString(), record.DoseId,
                record.RecordedOffline, record.PossibleDuplicate, record.DuplicateAcknowledged, Violation = violation, SafetyFlagId = flag?.Id
            }),
            record.DuplicateAcknowledged ? record.DuplicateReason : record.CorrectionReason, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/medication-administrations", ClinicalViews.ToResponse(record, false, flag?.Id));
    }

    private static async Task<IResult> ListAdministrations(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var records = await db.MedicationAdministrations.AsNoTracking().Where(a => a.AdmissionId == admissionId)
            .OrderByDescending(a => a.AdministeredAtUtc).ThenByDescending(a => a.CreatedAt).Take(1000).ToListAsync(ct);
        var superseded = records.Where(r => r.CorrectsRecordId is not null).Select(r => r.CorrectsRecordId!.Value).ToHashSet();
        var flags = await db.MedicationSafetyFlags.AsNoTracking().Where(f => f.AdmissionId == admissionId)
            .Select(f => new { f.AdministrationId, f.Id }).ToListAsync(ct);
        var flagByRecord = flags.ToDictionary(f => f.AdministrationId, f => f.Id);

        await AuditChartReadAsync(audit, userId, admission!, "MedicationAdministrations", ct);
        return Results.Ok(records.Select(r => ClinicalViews.ToResponse(r, superseded.Contains(r.Id), flagByRecord.TryGetValue(r.Id, out var f) ? f : null)).ToList());
    }

    private static async Task<IResult> ListFlags(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var flags = await db.MedicationSafetyFlags.AsNoTracking().Where(f => f.AdmissionId == admissionId).OrderByDescending(f => f.RaisedAtUtc).ToListAsync(ct);
        await AuditChartReadAsync(audit, userId, admission!, "MedicationSafetyFlags", ct);
        return Results.Ok(flags.Select(ClinicalViews.ToResponse).ToList());
    }

    private static async Task<IResult> ReviewFlag(
        Guid admissionId, Guid flagId, ReviewSafetyFlagRequest request, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var flag = await db.MedicationSafetyFlags.FirstOrDefaultAsync(f => f.Id == flagId && f.AdmissionId == admissionId, ct);
        if (flag is null)
            return InpatientAccessGuard.NotFound(http, "The medication safety flag could not be found.", "SAFETY_FLAG_NOT_FOUND");

        flag.Review(userId, request.Outcome, DateTimeOffset.UtcNow);
        if (await SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(MedicationSafetyFlag), flag.Id.ToString(), "ReviewMedicationSafetyFlag", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, flag.AdministrationId }), request.Outcome, ct);
        return Results.Ok(ClinicalViews.ToResponse(flag));
    }

    // Records that are not corrected by a later record (a correction replaces the record it names).
    private static IEnumerable<MedicationAdministration> Effective(IReadOnlyCollection<MedicationAdministration> records)
    {
        var superseded = records.Where(r => r.CorrectsRecordId is not null).Select(r => r.CorrectsRecordId!.Value).ToHashSet();
        return records.Where(r => !superseded.Contains(r.Id));
    }

    private static string? DuplicateViolation(MedicationOrder order, IReadOnlyList<MedicationAdministration> given, Guid? doseId, DateTimeOffset administeredAt)
    {
        if (order.ScheduleType != MedicationScheduleType.Prn)
            return given.Any(a => a.DoseId == doseId) ? "DOSE_ALREADY_GIVEN" : null;

        if (order.PrnMinIntervalMinutes is { } minutes &&
            given.Any(a => Math.Abs((administeredAt - a.AdministeredAtUtc).TotalMinutes) < minutes))
            return "PRN_INTERVAL_NOT_REACHED";
        if (order.PrnMaxDosesPer24Hours is { } max &&
            given.Count(a => a.AdministeredAtUtc > administeredAt.AddHours(-24) && a.AdministeredAtUtc <= administeredAt) >= max)
            return "PRN_MAX_DOSES_REACHED";
        return null;
    }

    private static string ViolationMessage(string code)
        => code switch
        {
            "DOSE_ALREADY_GIVEN" => "This dose was already recorded as given. Resend with acknowledgeDuplicate and a reason only if a second dose was really intended.",
            "PRN_INTERVAL_NOT_REACHED" => "The minimum interval of this PRN order has not passed since the last dose. Resend with acknowledgeDuplicate and a reason to record it anyway.",
            _ => "The maximum number of doses of this PRN order in 24 hours is reached. Resend with acknowledgeDuplicate and a reason to record it anyway."
        };

    private static async Task<string?> WitnessErrorAsync(IUserLookupService users, Guid? witnessUserId, Guid userId, Guid tenantId, CancellationToken ct)
    {
        if (witnessUserId is not { } witnessId)
            return "A high-alert medicine needs a witness (witnessUserId).";
        if (witnessId == userId)
            return "The witness must be another person.";
        var witness = await users.GetUserAccountAsync(witnessId, ct);
        if (witness is null || !witness.IsActive || witness.TenantId != tenantId ||
            !(string.Equals(witness.Role, Roles.Nurse, StringComparison.OrdinalIgnoreCase) || string.Equals(witness.Role, Roles.Doctor, StringComparison.OrdinalIgnoreCase)))
            return "The witness must be an active nurse or doctor of the tenant.";
        return null;
    }

    private static async Task<ChargeableServiceRenderedIntegrationEvent> MedicationItemAsync(
        IPriceListReader prices, PaymentOptions payments, Admission admission, MedicationOrder order, MedicationAdministration record, CancellationToken ct)
    {
        var quote = await prices.GetPriceAsync(new PriceQuery(admission.TenantId, admission.BranchId, ChargeableServiceTypes.InpatientMedication, order.PriceListCode,
            PayerId: admission.PayerId, AtUtc: record.AdministeredAtUtc), ct);
        var price = quote?.UnitPrice ?? 0m;
        return new ChargeableServiceRenderedIntegrationEvent(
            ChargeableServiceTypes.InpatientMedication,
            ModuleNames.Inpatient,
            record.Id,
            admission.PatientId,
            admission.TenantId,
            admission.BranchId,
            record.AuthorUserId,
            price,
            payments.Currency,
            InpatientCharges.OnAccountPaymentMethod,
            record.AdministeredAtUtc,
            ContractVersion: ChargeableServiceContract.CurrentVersion,
            ChargeItemId: record.Id,
            ServiceCode: quote?.Code ?? order.PriceListCode,
            Description: quote?.Name ?? order.DrugName,
            EncounterType: EncounterTypes.Inpatient,
            EncounterId: admission.Id,
            ServiceUnitType: ServiceUnitTypes.Ward,
            ServiceUnitId: admission.CurrentWardId,
            OrderedByUserId: order.OrderedByUserId,
            PayerId: admission.PayerId,
            Quantity: 1m,
            UnitPrice: price,
            ListUnitPrice: quote?.UnitPrice,
            PriceSource: quote is null ? ChargePriceSources.Unpriced : ChargePriceSources.PriceList,
            PriceListItemId: quote?.PriceListItemId,
            SettlementStatus: ChargeSettlementStatuses.OnAccount);
    }

    // Until ward shift assignments exist, alerts go to the care team: the attending and consulting doctors (or only the
    // attending doctor) and the primary nurses.
    private static IReadOnlyList<Guid> AlertRecipients(Admission admission, bool doctorsOnlyAttending = false)
        => admission.CareTeam
            .Where(m => m.IsActive && (m.Role == CareTeamRole.Attending || m.Role == CareTeamRole.PrimaryNurse || (!doctorsOnlyAttending && m.Role == CareTeamRole.Consulting)))
            .Select(m => m.UserId)
            .Distinct()
            .ToList();

    private static async Task<bool> IsAdultAsync(IUserLookupService users, Admission admission, InpatientOptions options, DateTimeOffset now, CancellationToken ct)
    {
        var basics = (await users.GetPatientBasicsAsync([admission.PatientId], admission.TenantId, ct)).GetValueOrDefault(admission.PatientId);
        if (basics is null)
            return false;
        var today = LocalTime.Today(options.ResolveTimeZone(), now);
        return basics.DateOfBirth.AddYears(EarlyWarningScoring.MinimumAgeYears) <= today;
    }

    internal static async Task<(Admission? Admission, Guid UserId, IResult? Denied)> LoadForReadAsync(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, InpatientOptions options, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return (null, Guid.Empty, InpatientAccessGuard.NoTenant(http));
        var admission = await LoadAdmissionAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return (null, userId, AdmissionEndpoints.AdmissionNotFound(http));
        if (!InpatientCareAccess.CanReadChart(admission, guard, userId, options, DateTimeOffset.UtcNow))
            return (null, userId, InpatientAccessGuard.Forbidden(http, "Only the admission's care team doctors and the tenant's nurses reach this chart."));
        return (admission, userId, null);
    }

    // New records need an open admission; a correction completes the record and is allowed while the chart is readable.
    internal static async Task<(Admission? Admission, Guid UserId, IResult? Denied)> LoadForWriteAsync(
        Guid admissionId, bool isCorrection, InpatientAccessGuard guard, InpatientDbContext db, InpatientOptions options, HttpContext http, CancellationToken ct)
    {
        if (guard.StaffTenantId is not { } tenantId || guard.UserId is not { } userId)
            return (null, Guid.Empty, InpatientAccessGuard.NoTenant(http));
        var admission = await LoadAdmissionAsync(db, admissionId, tenantId, ct);
        if (admission is null)
            return (null, userId, AdmissionEndpoints.AdmissionNotFound(http));
        if (!InpatientCareAccess.CanRecordCare(admission, guard, userId))
            return (null, userId, InpatientAccessGuard.Forbidden(http, "Only the admission's care team doctors and the tenant's nurses record care on this chart."));
        if (!admission.IsOpen && !(isCorrection && InpatientCareAccess.CanReadChart(admission, guard, userId, options, DateTimeOffset.UtcNow)))
            return (null, userId, AdmissionNotOpen(http));
        return (admission, userId, null);
    }

    private static Task<Admission?> LoadAdmissionAsync(InpatientDbContext db, Guid admissionId, Guid tenantId, CancellationToken ct)
        => db.Admissions.Include(a => a.CareTeam).FirstOrDefaultAsync(a => a.Id == admissionId && a.TenantId == tenantId, ct);

    internal static Task AuditChartReadAsync(IAuditLogService audit, Guid userId, Admission admission, string read, CancellationToken ct)
        => audit.LogAsync(userId, admission.TenantId, ModuleNames.Inpatient, nameof(Admission), admission.Id.ToString(), "ReadInpatientChart", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, Read = read }), null, ct);

    internal static async Task<IResult?> SaveAsync(InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return InpatientAccessGuard.Conflict(http, "The record was changed by another request. Reload it and try again.", "CONCURRENCY_CONFLICT");
        }
    }

    private static IResult AdmissionNotOpen(HttpContext http)
        => InpatientAccessGuard.Conflict(http, "The admission is closed; new clinical records need an open admission.", "ADMISSION_NOT_OPEN");

    private static IResult OrderNotFound(HttpContext http)
        => InpatientAccessGuard.NotFound(http, "The medication order could not be found.", "MEDICATION_ORDER_NOT_FOUND");

    internal static IResult RecordNotFound(HttpContext http)
        => InpatientAccessGuard.NotFound(http, "The clinical record to correct could not be found on this admission.", "CLINICAL_RECORD_NOT_FOUND");
}
