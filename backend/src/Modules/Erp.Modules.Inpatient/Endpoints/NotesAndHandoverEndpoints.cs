using System.Text.Json;
using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.Modules.Inpatient.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Inpatient.Endpoints;

public sealed record WriteClinicalNoteRequest(
    ClinicalNoteKind Kind,
    string Text,
    DateTimeOffset? RecordedOnDeviceAtUtc,
    Guid? CorrectsRecordId,
    ClinicalCorrectionKind? CorrectionKind,
    string? CorrectionReason,
    Guid? Id = null);

public sealed record ClinicalNoteResponse(
    Guid Id, Guid AdmissionId, string Kind, string Text, Guid AuthorUserId, string AuthorRole, DateTimeOffset? RecordedOnDeviceAtUtc,
    DateTimeOffset CreatedAtUtc, Guid? CorrectsRecordId, string? CorrectionKind, string? CorrectionReason, bool Superseded);

public sealed record HandoverEntryRequest(Guid AdmissionId, string? Situation, string? Background, string? Assessment, string? Recommendation);

public sealed record StartHandoverRequest(Guid WardId, DateOnly ShiftDate, string ShiftCode, Guid ReceivingNurseUserId, IReadOnlyList<HandoverEntryRequest> Entries, Guid? Id = null);

public sealed record ReplaceHandoverEntriesRequest(IReadOnlyList<HandoverEntryRequest> Entries);

public sealed record AcknowledgeHandoverRequest(string? Note);

public sealed record HandoverEntryResponse(Guid Id, Guid AdmissionId, string? Situation, string? Background, string? Assessment, string? Recommendation);

public sealed record HandoverResponse(
    Guid Id, Guid WardId, DateOnly ShiftDate, string ShiftCode, Guid OutgoingNurseUserId, Guid ReceivingNurseUserId, string Status,
    DateTimeOffset? GivenAtUtc, DateTimeOffset? AcknowledgedAtUtc, string? AcknowledgmentNote, DateTimeOffset CreatedAtUtc, IReadOnlyList<HandoverEntryResponse> Entries);

public sealed record HandoverDraftPatient(
    Guid AdmissionId, string AdmissionNumber, Guid PatientId, string? PatientName, string? BedLabel, DateTimeOffset AdmittedAtUtc,
    int? LatestEarlyWarningScore, string? LatestEarlyWarningBand, DateTimeOffset? LatestVitalsAtUtc, int OpenAlerts, int ActiveMedicationOrders,
    int DosesDueOrOverdueNextHours, int NotesSinceLastHandover);

public sealed record HandoverDraftResponse(Guid WardId, DateTimeOffset GeneratedAtUtc, DateTimeOffset? LastAcknowledgedHandoverAtUtc, IReadOnlyList<HandoverDraftPatient> Patients);

// Nursing and progress notes (append-only), and the structured SBAR shift handover: the outgoing nurse asks for a generated
// draft per patient, writes Situation, Background, Assessment and Recommendation, gives the handover, and only the
// receiving nurse acknowledges it, which freezes it.
public static class NotesAndHandoverEndpoints
{
    private const int DueHorizonHours = 4;

    public static IEndpointRouteBuilder MapNotesAndHandoverEndpoints(this IEndpointRouteBuilder app)
    {
        var admissions = app.MapGroup("/api/inpatient/admissions/{admissionId:guid}");
        admissions.MapPost("/notes", WriteNote).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("WriteClinicalNote").WithSummary("A nurse writes a Nursing note; a doctor of the care team writes a DoctorProgress note. Append-only: a correction names correctsRecordId. Accepts a client-generated id.")
            .WithErrorCodes("ADMISSION_NOT_FOUND", "ADMISSION_NOT_OPEN", "CLINICAL_RECORD_NOT_FOUND")
            .Produces<ClinicalNoteResponse>(StatusCodes.Status201Created);
        admissions.MapGet("/notes", ListNotes).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListClinicalNotes").WithSummary("Notes of the admission, newest first (audited chart read).")
            .WithErrorCodes("ADMISSION_NOT_FOUND")
            .Produces<IReadOnlyList<ClinicalNoteResponse>>();

        app.MapGet("/api/inpatient/wards/{wardId:guid}/handover-draft", Draft).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("GetHandoverDraft").WithSummary("Nurses: per open admission of the ward, the latest early warning score, open alerts, active orders, doses due or overdue in the next 4 hours and notes since the ward's last acknowledged handover (audited chart read).")
            .WithErrorCodes("WARD_NOT_FOUND")
            .Produces<HandoverDraftResponse>();

        var handovers = app.MapGroup("/api/inpatient/handovers");
        handovers.MapPost("/", Start).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("StartHandover").WithSummary("The outgoing nurse starts a Draft handover of a ward and shift for a receiving nurse of the tenant, with one SBAR entry per open admission of the ward. Accepts a client-generated id.")
            .WithErrorCodes("WARD_NOT_FOUND", "ADMISSION_NOT_FOUND", "NURSE_NOT_ELIGIBLE")
            .Produces<HandoverResponse>(StatusCodes.Status201Created);
        handovers.MapGet("/", List).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("ListHandovers").WithSummary("Nurses: handovers of a ward (wardId), newest first, without entries.")
            .WithErrorCodes("WARD_NOT_FOUND")
            .Produces<IReadOnlyList<HandoverResponse>>();
        handovers.MapGet("/{handoverId:guid}", Get).RequireAuthorization(Policies.HospitalClinicalRead)
            .WithName("GetHandover").WithSummary("Nurses of the tenant: one handover with its SBAR entries (audited chart read).")
            .WithErrorCodes("HANDOVER_NOT_FOUND")
            .Produces<HandoverResponse>();
        handovers.MapPut("/{handoverId:guid}/entries", ReplaceEntries).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("ReplaceHandoverEntries").WithSummary("The outgoing nurse replaces the entries of a Draft handover.")
            .WithErrorCodes("HANDOVER_NOT_FOUND", "ADMISSION_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<HandoverResponse>();
        handovers.MapPost("/{handoverId:guid}/give", Give).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("GiveHandover").WithSummary("The outgoing nurse gives the handover; the receiving nurse is notified (HANDOVER_PENDING_ACK).")
            .WithErrorCodes("HANDOVER_NOT_FOUND", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<HandoverResponse>();
        handovers.MapPost("/{handoverId:guid}/acknowledge", Acknowledge).RequireAuthorization(Policies.HospitalClinicalRead).AllowWhenModuleReadOnly()
            .WithName("AcknowledgeHandover").WithSummary("Only the receiving nurse acknowledges a given handover; acknowledgment freezes it.")
            .WithErrorCodes("HANDOVER_NOT_FOUND", "HANDOVER_ALREADY_ACKNOWLEDGED", "INVALID_STATUS_TRANSITION", "CONCURRENCY_CONFLICT")
            .Produces<HandoverResponse>();
        return app;
    }

    private static async Task<IResult> WriteNote(
        Guid admissionId, WriteClinicalNoteRequest request, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForWriteAsync(admissionId, request.CorrectsRecordId is not null, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;
        if (request.Kind == ClinicalNoteKind.Nursing ? !guard.IsNurse : !guard.IsDoctor)
            return InpatientAccessGuard.Forbidden(http, "Nurses write nursing notes; doctors of the care team write progress notes.");

        if (request.Id is { } clientId && await db.ClinicalNotes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == clientId && n.AdmissionId == admissionId, ct) is { } existing)
            return Results.Ok(ToResponse(existing, false));
        if (request.CorrectsRecordId is { } target && !await db.ClinicalNotes.AnyAsync(n => n.Id == target && n.AdmissionId == admissionId, ct))
            return ClinicalEndpoints.RecordNotFound(http);

        var note = ClinicalNote.Write(request.Id, admission!, request.Kind, request.Text, userId, guard.Role, guard.DeviceId, request.RecordedOnDeviceAtUtc,
            request.CorrectsRecordId, request.CorrectionKind, request.CorrectionReason, DateTimeOffset.UtcNow);
        db.ClinicalNotes.Add(note);
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, admission!.TenantId, ModuleNames.Inpatient, nameof(ClinicalNote), note.Id.ToString(),
            note.CorrectsRecordId is null ? "WriteClinicalNote" : "CorrectClinicalNote", null,
            JsonSerializer.Serialize(new { admission.PatientId, AdmissionId = admission.Id, Kind = note.Kind.ToString(), note.CorrectsRecordId }), note.CorrectionReason, ct);
        return Results.Created($"/api/v1/inpatient/admissions/{admissionId}/notes", ToResponse(note, false));
    }

    private static async Task<IResult> ListNotes(
        Guid admissionId, InpatientAccessGuard guard, InpatientDbContext db, IOptions<InpatientOptions> options, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        var (admission, userId, denied) = await ClinicalEndpoints.LoadForReadAsync(admissionId, guard, db, options.Value, http, ct);
        if (denied is not null)
            return denied;

        var notes = await db.ClinicalNotes.AsNoTracking().Where(n => n.AdmissionId == admissionId).OrderByDescending(n => n.CreatedAt).Take(500).ToListAsync(ct);
        var superseded = notes.Where(n => n.CorrectsRecordId is not null).Select(n => n.CorrectsRecordId!.Value).ToHashSet();
        await ClinicalEndpoints.AuditChartReadAsync(audit, userId, admission!, "Notes", ct);
        return Results.Ok(notes.Select(n => ToResponse(n, superseded.Contains(n.Id))).ToList());
    }

    private static async Task<IResult> Draft(
        Guid wardId, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, IOptions<InpatientOptions> options,
        IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (NurseContext(guard, http) is { } refused)
            return refused;
        var tenantId = guard.StaffTenantId!.Value;
        if (!await db.Wards.AnyAsync(w => w.Id == wardId && w.TenantId == tenantId, ct))
            return WardNotFound(http);

        var now = DateTimeOffset.UtcNow;
        var admissions = await db.Admissions.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.CurrentWardId == wardId && (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeOrdered))
            .OrderBy(a => a.AdmittedAtUtc).ToListAsync(ct);
        var ids = admissions.Select(a => a.Id).ToList();
        var lastHandover = await db.HandoverSessions.AsNoTracking()
            .Where(h => h.WardId == wardId && h.Status == HandoverStatus.Acknowledged)
            .MaxAsync(h => (DateTimeOffset?)h.AcknowledgedAtUtc, ct);
        var since = lastHandover ?? now.AddHours(-24);

        var recent = now.AddDays(-7);
        var vitals = (await db.VitalSigns.AsNoTracking().Where(v => ids.Contains(v.AdmissionId) && v.EarlyWarningScore != null && v.TakenAtUtc > recent)
                .Select(v => new { v.AdmissionId, v.EarlyWarningScore, v.EarlyWarningBand, v.TakenAtUtc })
                .ToListAsync(ct))
            .GroupBy(v => v.AdmissionId)
            .Select(g => g.OrderByDescending(v => v.TakenAtUtc).First())
            .ToList();
        var openAlerts = await db.EarlyWarningAlerts.AsNoTracking().Where(a => ids.Contains(a.AdmissionId) && a.AcknowledgedAtUtc == null)
            .GroupBy(a => a.AdmissionId).Select(g => new { AdmissionId = g.Key, Count = g.Count() }).ToListAsync(ct);
        var orders = await db.MedicationOrders.AsNoTracking().Where(o => ids.Contains(o.AdmissionId) && o.Status == MedicationOrderStatus.Active).ToListAsync(ct);
        var given = await db.MedicationAdministrations.AsNoTracking().Where(a => ids.Contains(a.AdmissionId) && a.DoseId != null)
            .Select(a => new { a.Id, a.DoseId, a.CorrectsRecordId, a.CorrectionKind }).ToListAsync(ct);
        var superseded = given.Where(a => a.CorrectsRecordId != null).Select(a => a.CorrectsRecordId!.Value).ToHashSet();
        var recordedDoses = given.Where(a => !superseded.Contains(a.Id) && a.CorrectionKind != ClinicalCorrectionKind.EnteredInError).Select(a => a.DoseId!.Value).ToHashSet();
        var notes = await db.ClinicalNotes.AsNoTracking().Where(n => ids.Contains(n.AdmissionId) && n.CreatedAt > since)
            .GroupBy(n => n.AdmissionId).Select(g => new { AdmissionId = g.Key, Count = g.Count() }).ToListAsync(ct);
        var bedIds = admissions.Select(a => a.CurrentBedId).ToList();
        var beds = await db.Beds.AsNoTracking().Where(b => bedIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Label, ct);
        var patients = await users.GetPatientBasicsAsync(admissions.Select(a => a.PatientId), tenantId, ct);

        var zone = options.Value.ResolveTimeZone();
        var lateWindow = TimeSpan.FromMinutes(Math.Max(options.Value.DoseLateMinutes, options.Value.TimeCriticalDoseLateMinutes));
        var rows = admissions.Select(a =>
        {
            var latest = vitals.FirstOrDefault(v => v.AdmissionId == a.Id);
            var due = orders.Where(o => o.AdmissionId == a.Id)
                .SelectMany(o => MedicationSchedule.Doses(o, now - lateWindow - TimeSpan.FromHours(12), now.AddHours(DueHorizonHours), zone))
                .Count(d => !recordedDoses.Contains(d.DoseId));
            return new HandoverDraftPatient(a.Id, a.AdmissionNumber, a.PatientId, patients.GetValueOrDefault(a.PatientId)?.FullName, beds.GetValueOrDefault(a.CurrentBedId),
                a.AdmittedAtUtc, latest?.EarlyWarningScore, latest?.EarlyWarningBand?.ToString(), latest?.TakenAtUtc,
                openAlerts.FirstOrDefault(x => x.AdmissionId == a.Id)?.Count ?? 0, orders.Count(o => o.AdmissionId == a.Id), due,
                notes.FirstOrDefault(x => x.AdmissionId == a.Id)?.Count ?? 0);
        }).ToList();

        await audit.LogAsync(guard.UserId, tenantId, ModuleNames.Inpatient, nameof(Ward), wardId.ToString(), "ReadInpatientChart", null,
            JsonSerializer.Serialize(new { WardId = wardId, Read = "HandoverDraft", Admissions = ids }), null, ct);
        return Results.Ok(new HandoverDraftResponse(wardId, now, lastHandover, rows));
    }

    private static async Task<IResult> Start(
        StartHandoverRequest request, InpatientAccessGuard guard, InpatientDbContext db, IUserLookupService users, IAuditLogService audit,
        HttpContext http, CancellationToken ct)
    {
        if (NurseContext(guard, http) is { } refused)
            return refused;
        var tenantId = guard.StaffTenantId!.Value;
        var userId = guard.UserId!.Value;
        var ward = await db.Wards.AsNoTracking().FirstOrDefaultAsync(w => w.Id == request.WardId && w.TenantId == tenantId, ct);
        if (ward is null)
            return WardNotFound(http);
        if (request.Id is { } clientId && await LoadAsync(db, clientId, tenantId, ct) is { } existing)
            return Results.Ok(ToResponse(existing));

        var receiving = await users.GetUserAccountAsync(request.ReceivingNurseUserId, ct);
        if (receiving is null || !receiving.IsActive || receiving.TenantId != tenantId || receiving.UserId == userId ||
            !string.Equals(receiving.Role, Roles.Nurse, StringComparison.OrdinalIgnoreCase))
            return InpatientAccessGuard.BadRequest(http, "The receiving nurse must be another active nurse of the tenant.", "NURSE_NOT_ELIGIBLE");

        var entries = await EntriesAsync(db, request.WardId, tenantId, request.Entries, ct);
        if (entries is null)
            return AdmissionEndpoints.AdmissionNotFound(http);

        var now = DateTimeOffset.UtcNow;
        var session = HandoverSession.Start(request.Id, tenantId, ward.BranchId, ward.Id, request.ShiftDate, request.ShiftCode, userId, request.ReceivingNurseUserId, now);
        session.ReplaceEntries(entries, userId, now);
        db.HandoverSessions.Add(session);
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(userId, tenantId, ModuleNames.Inpatient, nameof(HandoverSession), session.Id.ToString(), "StartHandover", null,
            JsonSerializer.Serialize(new { session.WardId, session.ShiftDate, session.ShiftCode, session.ReceivingNurseUserId, Entries = session.Entries.Count }), null, ct);
        return Results.Created($"/api/v1/inpatient/handovers/{session.Id}", ToResponse(session));
    }

    private static async Task<IResult> List(Guid? wardId, InpatientAccessGuard guard, InpatientDbContext db, HttpContext http, CancellationToken ct)
    {
        if (NurseContext(guard, http) is { } refused)
            return refused;
        var tenantId = guard.StaffTenantId!.Value;
        if (wardId is not { } ward || !await db.Wards.AnyAsync(w => w.Id == ward && w.TenantId == tenantId, ct))
            return WardNotFound(http);

        var sessions = await db.HandoverSessions.AsNoTracking().Where(h => h.WardId == ward && h.TenantId == tenantId)
            .OrderByDescending(h => h.CreatedAt).Take(100).ToListAsync(ct);
        return Results.Ok(sessions.Select(ToResponse).ToList());
    }

    private static async Task<IResult> Get(Guid handoverId, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (NurseContext(guard, http) is { } refused)
            return refused;
        var session = await LoadAsync(db, handoverId, guard.StaffTenantId!.Value, ct);
        if (session is null)
            return HandoverNotFound(http);
        await audit.LogAsync(guard.UserId, session.TenantId, ModuleNames.Inpatient, nameof(HandoverSession), session.Id.ToString(), "ReadInpatientChart", null,
            JsonSerializer.Serialize(new { session.WardId, Read = "Handover", Admissions = session.Entries.Select(e => e.AdmissionId) }), null, ct);
        return Results.Ok(ToResponse(session));
    }

    private static async Task<IResult> ReplaceEntries(
        Guid handoverId, ReplaceHandoverEntriesRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (NurseContext(guard, http) is { } refused)
            return refused;
        var tenantId = guard.StaffTenantId!.Value;
        var session = await LoadAsync(db, handoverId, tenantId, ct);
        if (session is null)
            return HandoverNotFound(http);
        var entries = await EntriesAsync(db, session.WardId, tenantId, request.Entries, ct);
        if (entries is null)
            return AdmissionEndpoints.AdmissionNotFound(http);

        var old = session.Entries.ToList();
        var fresh = session.ReplaceEntries(entries, guard.UserId!.Value, DateTimeOffset.UtcNow);
        db.HandoverEntries.RemoveRange(old);
        db.HandoverEntries.AddRange(fresh);
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(guard.UserId, tenantId, ModuleNames.Inpatient, nameof(HandoverSession), session.Id.ToString(), "EditHandover", null,
            JsonSerializer.Serialize(new { Entries = fresh.Count }), null, ct);
        return Results.Ok(ToResponse(session));
    }

    private static async Task<IResult> Give(
        Guid handoverId, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, IIntegrationEventDispatcher dispatcher, HttpContext http, CancellationToken ct)
    {
        if (NurseContext(guard, http) is { } refused)
            return refused;
        var session = await LoadAsync(db, handoverId, guard.StaffTenantId!.Value, ct);
        if (session is null)
            return HandoverNotFound(http);

        var now = DateTimeOffset.UtcNow;
        session.Give(guard.UserId!.Value, now);
        db.AddIntegrationEvent(new HandoverPendingIntegrationEvent(session.Id, session.TenantId, session.WardId, session.ReceivingNurseUserId, now));
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await dispatcher.FlushPendingAsync(ct);
        await audit.LogAsync(guard.UserId, session.TenantId, ModuleNames.Inpatient, nameof(HandoverSession), session.Id.ToString(), "GiveHandover", null, null, null, ct);
        return Results.Ok(ToResponse(session));
    }

    private static async Task<IResult> Acknowledge(
        Guid handoverId, AcknowledgeHandoverRequest request, InpatientAccessGuard guard, InpatientDbContext db, IAuditLogService audit, HttpContext http, CancellationToken ct)
    {
        if (NurseContext(guard, http) is { } refused)
            return refused;
        var session = await LoadAsync(db, handoverId, guard.StaffTenantId!.Value, ct);
        if (session is null)
            return HandoverNotFound(http);

        var now = DateTimeOffset.UtcNow;
        session.Acknowledge(guard.UserId!.Value, request.Note, now);
        if (await ClinicalEndpoints.SaveAsync(db, http, ct) is { } error)
            return error;
        await audit.LogAsync(guard.UserId, session.TenantId, ModuleNames.Inpatient, nameof(HandoverSession), session.Id.ToString(), "AcknowledgeHandover", null,
            JsonSerializer.Serialize(new { MinutesToAcknowledge = session.GivenAtUtc is { } given ? (int)(now - given).TotalMinutes : (int?)null }), null, ct);
        return Results.Ok(ToResponse(session));
    }

    // Handovers are nursing work: only nurses of the tenant reach them.
    private static IResult? NurseContext(InpatientAccessGuard guard, HttpContext http)
    {
        if (guard.StaffTenantId is null || guard.UserId is null)
            return InpatientAccessGuard.NoTenant(http);
        return guard.IsNurse ? null : InpatientAccessGuard.Forbidden(http, "Shift handovers are written and read by the tenant's nurses.");
    }

    // Null when an entry names an admission that is not open in this ward of the tenant.
    private static async Task<List<(Guid, Guid, string?, string?, string?, string?)>?> EntriesAsync(
        InpatientDbContext db, Guid wardId, Guid tenantId, IReadOnlyList<HandoverEntryRequest> entries, CancellationToken ct)
    {
        var ids = entries.Select(e => e.AdmissionId).Distinct().ToList();
        var patients = await db.Admissions.AsNoTracking()
            .Where(a => ids.Contains(a.Id) && a.TenantId == tenantId && a.CurrentWardId == wardId &&
                        (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeOrdered))
            .ToDictionaryAsync(a => a.Id, a => a.PatientId, ct);
        if (patients.Count != ids.Count)
            return null;
        return entries.Select(e => (e.AdmissionId, patients[e.AdmissionId], e.Situation, e.Background, e.Assessment, e.Recommendation)).ToList();
    }

    private static Task<HandoverSession?> LoadAsync(InpatientDbContext db, Guid id, Guid tenantId, CancellationToken ct)
        => db.HandoverSessions.Include(h => h.Entries).FirstOrDefaultAsync(h => h.Id == id && h.TenantId == tenantId, ct);

    private static ClinicalNoteResponse ToResponse(ClinicalNote n, bool superseded)
        => new(n.Id, n.AdmissionId, n.Kind.ToString(), n.Text, n.AuthorUserId, n.AuthorRole, n.RecordedOnDeviceAtUtc, n.CreatedAt, n.CorrectsRecordId,
            n.CorrectionKind?.ToString(), n.CorrectionReason, superseded);

    private static HandoverResponse ToResponse(HandoverSession h)
        => new(h.Id, h.WardId, h.ShiftDate, h.ShiftCode, h.OutgoingNurseUserId, h.ReceivingNurseUserId, h.Status.ToString(), h.GivenAtUtc, h.AcknowledgedAtUtc,
            h.AcknowledgmentNote, h.CreatedAt,
            h.Entries.Select(e => new HandoverEntryResponse(e.Id, e.AdmissionId, e.Situation, e.Background, e.Assessment, e.Recommendation)).ToList());

    private static IResult WardNotFound(HttpContext http)
        => InpatientAccessGuard.NotFound(http, "The ward could not be found.", "WARD_NOT_FOUND");

    private static IResult HandoverNotFound(HttpContext http)
        => InpatientAccessGuard.NotFound(http, "The handover could not be found.", "HANDOVER_NOT_FOUND");
}
