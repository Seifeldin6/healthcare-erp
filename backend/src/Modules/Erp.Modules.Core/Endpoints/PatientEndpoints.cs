using System.Security.Claims;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Handlers;
using Erp.Modules.Core.Services.Legal;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

public static class PatientEndpoints
{
    public static IEndpointRouteBuilder MapPatientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/patients");

        group.MapGet("/me/clinical-summary", GetMyClinicalSummary)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("GetMyClinicalSummary")
            .WithErrorCodes("PATIENT_NOT_FOUND", "CLINICAL_SUMMARY_NOT_FOUND")
            .Produces<PatientClinicalSummaryDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPut("/me/clinical-summary", UpdateMyClinicalSummary)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("UpdateMyClinicalSummary")
            .WithSummary("Replaces the patient's own clinical summary lists. Send expectedRowVersion (rowVersion from the last read) to get 409 CONCURRENCY_CONFLICT instead of overwriting an entry added since.")
            .WithErrorCodes("PATIENT_NOT_FOUND", "CONCURRENCY_CONFLICT")
            .Produces<PatientClinicalSummaryResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/{patientId:guid}/clinical-summary", GetPatientClinicalSummary)
            .RequireAuthorization(Policies.PatientSummaryRead)
            .WithName("GetPatientClinicalSummary")
            .WithErrorCodes("PATIENT_NOT_FOUND", "CLINICAL_SUMMARY_NOT_FOUND")
            .Produces<PatientClinicalSummaryDetailResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetMyClinicalSummary(
        ClaimsPrincipal principal,
        CoreDbContext db,
        PatientIdentityProtector identity,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userIdStr = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
            ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(userIdStr, out var userId))
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (patient is null)
            return Results.NotFound(ErrorResponse.NotFound("Patient profile could not be found.", code: "PATIENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var summary = await db.PatientClinicalSummaries
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.PatientId == patient.Id, ct);

        if (summary is null)
            return Results.NotFound(ErrorResponse.NotFound("Clinical summary could not be found.", code: "CLINICAL_SUMMARY_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);

        return Results.Ok(new PatientClinicalSummaryDetailResponse(
            MapPatient(patient, user, identity),
            MapSummary(summary)));
    }

    private static async Task<IResult> UpdateMyClinicalSummary(
        UpdateClinicalSummaryRequest request,
        ClaimsPrincipal principal,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var userIdStr = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
            ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(userIdStr, out var userId))
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (patient is null)
            return Results.NotFound(ErrorResponse.NotFound("Patient profile could not be found.", code: "PATIENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // Every field was checked as JSON by UpdateClinicalSummaryRequestValidator; blank fields become an empty list.
        var allergiesJson = NormaliseJsonOrDefault(request.AllergiesJson);
        var chronicConditionsJson = NormaliseJsonOrDefault(request.ChronicConditionsJson);
        var activeMedicationsJson = NormaliseJsonOrDefault(request.ActiveMedicationsJson);
        var majorSurgeriesJson = NormaliseJsonOrDefault(request.MajorSurgeriesJson);

        // Same lock as the visit and prescription handlers, so a medication they add is never overwritten by this save.
        // The edit replaces whole lists: a client that sends the rowVersion it read gets 409 if an entry arrived since.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await ClinicalSummaryLock.AcquireAsync(db, patient.Id, ct);
        var summary = await db.PatientClinicalSummaries
            .FirstOrDefaultAsync(s => s.PatientId == patient.Id, ct);

        if (request.ExpectedRowVersion is { } expected && summary is not null && summary.RowVersion != expected)
            return Results.Conflict(ErrorResponse.Conflict("The clinical summary was changed since you read it. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: httpContext.TraceIdentifier));

        if (summary is null)
        {
            summary = PatientClinicalSummary.Create(patient.Id);
            summary.Update(allergiesJson, chronicConditionsJson, activeMedicationsJson,
                request.ActiveHerbalPrescriptionsJson is null ? "[]" : NormaliseJsonOrDefault(request.ActiveHerbalPrescriptionsJson),
                majorSurgeriesJson);
            db.PatientClinicalSummaries.Add(summary);
        }
        else
        {
            summary.Update(
                allergiesJson,
                chronicConditionsJson,
                activeMedicationsJson,
                request.ActiveHerbalPrescriptionsJson is null
                    ? summary.ActiveHerbalPrescriptionsJson
                    : NormaliseJsonOrDefault(request.ActiveHerbalPrescriptionsJson),
                majorSurgeriesJson);
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok(MapSummary(summary));
    }

    private static async Task<IResult> GetPatientClinicalSummary(
        Guid patientId,
        ClaimsPrincipal principal,
        CoreDbContext db,
        ICurrentUserService currentUser,
        IHospitalCareRelationshipReader careRelationshipReader,
        IConsultationConsentReader consultationConsentReader,
        ICrossTenantHistoryGate historyGate,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } callerUserId)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        // Hospital staff need an active booking relationship; consultants need a consultation for which the patient granted
        // clinical summary consent. The check runs before any lookup so unrelated callers cannot probe patient ids.
        var role = currentUser.Role ?? string.Empty;
        var isHospitalClinician = string.Equals(role, Roles.Doctor, StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(role, Roles.Nurse, StringComparison.OrdinalIgnoreCase);
        var isTreatingClinician = isHospitalClinician &&
                                  await careRelationshipReader.HasActiveCareRelationshipAsync(patientId, callerUserId, role, currentUser.TenantId, ct);

        // Consultants (and a Doctor who also holds a consultant profile) get the consultant brief only: allergies, current
        // medications, chronic conditions and major surgeries, without identity documents or contact details.
        var hasAccess = isTreatingClinician ||
                        ((!isHospitalClinician || string.Equals(role, Roles.Doctor, StringComparison.OrdinalIgnoreCase)) &&
                         await consultationConsentReader.HasClinicalSummaryConsentAsync(patientId, callerUserId, ct));

        if (!hasAccess)
        {
            return Results.Json(
                ErrorResponse.Forbidden("You do not have an active care relationship or consent to view this patient's clinical summary.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId, ct);
        if (patient is null)
            return Results.NotFound(ErrorResponse.NotFound("Patient could not be found.", code: "PATIENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var summary = await db.PatientClinicalSummaries
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.PatientId == patientId, ct);

        if (summary is null)
            return Results.NotFound(ErrorResponse.NotFound("Clinical summary could not be found.", code: "CLINICAL_SUMMARY_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // Patient-entered sections (allergies, chronic conditions, surgeries) are shown to the treating clinician as they
        // are; medications recorded by other providers need the patient's history-sharing consent (owner decision, task 08).
        // The consultant brief keeps only the medications themselves.
        PatientClinicalSummaryResponse view;
        var historySharing = false;
        var tenantApproved = false;
        var crossTenant = false;
        if (isTreatingClinician)
        {
            var tenantId = currentUser.TenantId ?? Guid.Empty;
            // Other providers' records need the history-sharing consent and the patient's approval of this tenant (M-02).
            var gate = await historyGate.EvaluateAsync(patientId, tenantId, ct);
            historySharing = gate.HistorySharing;
            tenantApproved = gate.TenantApproved;
            var medications = ClinicalSummaryProjection.ForTreatingClinician(summary.ActiveMedicationsJson, tenantId, gate.Allowed);
            var herbal = ClinicalSummaryProjection.ForTreatingClinician(summary.ActiveHerbalPrescriptionsJson, tenantId, gate.Allowed);
            crossTenant = medications.IncludedOtherProviders || herbal.IncludedOtherProviders;
            view = MapSummary(summary) with
            {
                ActiveMedicationsJson = medications.Json,
                ActiveHerbalPrescriptionsJson = herbal.Json,
                OtherProviderRecordsHidden = medications.HidOtherProviders || herbal.HidOtherProviders
            };
        }
        else
        {
            view = MapSummary(summary) with
            {
                ActiveMedicationsJson = ClinicalSummaryProjection.ForConsultantBrief(summary.ActiveMedicationsJson),
                ActiveHerbalPrescriptionsJson = ClinicalSummaryProjection.ForConsultantBrief(summary.ActiveHerbalPrescriptionsJson)
            };
        }

        var auditLog = AuditLog.Create(
            currentUser.UserId,
            currentUser.TenantId,
            moduleName: ModuleNames.Core,
            entityName: "PatientClinicalSummary",
            entityId: summary.Id.ToString(),
            AuditActionType.AccessClinicalSummary,
            oldValuesJson: null,
            newValuesJson: JsonSerializer.Serialize(new
            {
                PatientId = patientId,
                Endpoint = $"GET {httpContext.Request.Path}",
                ActorRole = role,
                View = isTreatingClinician ? "Full" : "ConsultantBrief",
                HistorySharing = historySharing,
                TenantApproved = tenantApproved,
                CrossTenant = crossTenant
            }));

        db.AuditLogs.Add(auditLog);
        await db.SaveChangesAsync(ct);

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == patient.UserId, ct);

        return Results.Ok(new PatientClinicalSummaryDetailResponse(
            isTreatingClinician ? MapPatient(patient, user, reveal: null) : MapPatientBrief(patient, user),
            view));
    }

    private static bool TryNormaliseJson(string? value, out string result)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            result = "[]";
            return true;
        }

        try
        {
            using var doc = JsonDocument.Parse(value);
            result = value;
            return true;
        }
        catch (JsonException)
        {
            result = string.Empty;
            return false;
        }
    }

    private static string NormaliseJsonOrDefault(string? value)
        => TryNormaliseJson(value, out var result) ? result : "[]";

    // The patient's own view decrypts the identity numbers; a treating clinician sees them masked (they identify the
    // patient at the desk, not in the clinic).
    private static PatientProfileResponse MapPatient(Patient p, User? u, PatientIdentityProtector? reveal) => new(
        p.Id,
        p.UserId,
        u?.FullName,
        u?.Email,
        reveal?.TryReveal(p.NationalIdCiphertext, p.NationalIdKeyId) ?? PatientIdentityProtector.MaskNationalId(p.NationalIdLast4),
        p.DateOfBirth,
        p.Gender.ToString(),
        p.BloodType.ToString(),
        p.WeightKg,
        p.HeightCm,
        p.EmergencyContactName,
        p.EmergencyContactPhone,
        AgeInYears(p.DateOfBirth),
        p.Nationality,
        reveal?.TryReveal(p.PassportNumberCiphertext, p.PassportNumberKeyId) ?? PatientIdentityProtector.MaskPassport(p.PassportNumberLast4));

    // A child's weight recorded by a guardian on a consultation request is part of the brief (dosing needs it with the age).
    private static PatientProfileResponse MapPatientBrief(Patient p, User? u) => new(
        p.Id,
        p.UserId,
        u?.FullName,
        null,
        null,
        null,
        p.Gender.ToString(),
        null,
        p.WeightRecordedAtUtc.HasValue ? p.WeightKg : null,
        null,
        null,
        null,
        AgeInYears(p.DateOfBirth),
        WeightRecordedAtUtc: p.WeightRecordedAtUtc);

    private static int AgeInYears(DateOnly dateOfBirth)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var age = today.Year - dateOfBirth.Year;
        return dateOfBirth > today.AddYears(-age) ? age - 1 : age;
    }

    private static PatientClinicalSummaryResponse MapSummary(PatientClinicalSummary s) => new(
        s.Id,
        s.PatientId,
        s.AllergiesJson,
        s.ChronicConditionsJson,
        s.ActiveMedicationsJson,
        s.ActiveHerbalPrescriptionsJson,
        s.MajorSurgeriesJson,
        s.LastUpdatedAtUtc,
        RowVersion: s.RowVersion);

    public sealed record UpdateClinicalSummaryRequest(
        string AllergiesJson,
        string ChronicConditionsJson,
        string ActiveMedicationsJson,
        string MajorSurgeriesJson,
        string? ActiveHerbalPrescriptionsJson = null,
        uint? ExpectedRowVersion = null);

    // For the consultant brief (consultant or pharmacist access) only Id, UserId, FullName, Gender and AgeYears are filled;
    // identity, contact and body data are null.
    public sealed record PatientProfileResponse(
        Guid Id,
        Guid UserId,
        string? FullName,
        string? Email,
        string? NationalId,
        DateOnly? DateOfBirth,
        string Gender,
        string? BloodType,
        decimal? WeightKg,
        decimal? HeightCm,
        string? EmergencyContactName,
        string? EmergencyContactPhone,
        int AgeYears,
        string? Nationality = null,
        string? PassportNumber = null,
        DateTimeOffset? WeightRecordedAtUtc = null);

    // OtherProviderRecordsHidden is set only on a treating clinician's view: true when medications recorded by other
    // providers were left out because the patient has no active history-sharing consent.
    public sealed record PatientClinicalSummaryResponse(
        Guid Id,
        Guid PatientId,
        string AllergiesJson,
        string ChronicConditionsJson,
        string ActiveMedicationsJson,
        string ActiveHerbalPrescriptionsJson,
        string MajorSurgeriesJson,
        DateTimeOffset LastUpdatedAtUtc,
        bool? OtherProviderRecordsHidden = null,
        uint? RowVersion = null);

    public sealed record PatientClinicalSummaryDetailResponse(
        PatientProfileResponse Patient,
        PatientClinicalSummaryResponse ClinicalSummary);
}
