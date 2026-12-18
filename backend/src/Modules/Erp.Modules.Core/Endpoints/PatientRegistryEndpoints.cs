using System.Security.Cryptography;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Legal;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// The tenant's patient registry: front desk registration of patients without an app account (with the signed consent),
// family links (a child registered as the dependent of a guardian), staff search, duplicate detection and merge. Patients
// stay platform-wide (one PatientId); a tenant reaches a patient through its own file number, opened at registration or by
// the first service it renders. National IDs and passport numbers are stored encrypted and found through a keyed hash.
// Nothing here returns clinical data, and SuperAdmin has no route.
public static class PatientRegistryEndpoints
{
    public const int AdultAge = 18;

    public static IEndpointRouteBuilder MapPatientRegistryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tenant/patients");

        group.MapPost("/", RegisterPatient)
            .RequireAuthorization(Policies.PatientConsentDesk)
            .WithName("RegisterDeskPatient")
            .WithSummary("Registers a patient who has no app account, with the consent the patient signed at the desk, and opens the tenant's file. An Egyptian sends nationalId; a foreign patient sends passportNumber and nationality instead. Accepts a client-generated id. An existing patient with the same document and date of birth is linked instead (200). A child without a document is registered as a dependent of a guardian (POST /{guardianPatientId}/dependents).")
            .WithErrorCodes("TENANT_REQUIRED", "NATIONAL_ID_INVALID", "NATIONAL_ID_ALREADY_EXISTS", "PASSPORT_ALREADY_EXISTS", "IDENTITY_DOCUMENT_REQUIRED",
                "PHONE_ALREADY_EXISTS", "EMAIL_ALREADY_EXISTS", "POSSIBLE_DUPLICATE_PATIENT", "DUPLICATE_RESOURCE", "FILE_NOT_FOUND",
                LegalRecordService.DocumentNotFoundCode, LegalRecordService.VersionOutdatedCode)
            .Produces<RegisteredPatientResponse>(StatusCodes.Status201Created)
            .Produces<RegisteredPatientResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/search", SearchPatients)
            .RequireAuthorization(Policies.TenantStaff)
            .RequireRateLimiting(RateLimitPolicies.PatientSearch)
            .WithName("SearchPatients")
            .WithSummary("Finds patients by name (the tenant's own patients), exact phone, exact national id, exact passport number (with nationality) or the tenant's file number. Exact phone, national id and passport matches also find patients the tenant has no file for, masked, and a national id or passport match also lists that patient's dependents. Rate-limited and audited; never returns clinical data.")
            .WithErrorCodes("TENANT_REQUIRED")
            .Produces<PagedResult<PatientRegistryCard>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapGet("/duplicates", GetDuplicates)
            .RequireAuthorization(Policies.PatientConsentDesk)
            .WithName("ListPossibleDuplicatePatients")
            .WithSummary("Groups of the tenant's patients with the same name (ignoring case, spacing and Arabic letter variants) and date of birth.")
            .WithErrorCodes("TENANT_REQUIRED")
            .Produces<PagedResult<DuplicatePatientGroup>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        group.MapGet("/{patientId:guid}", GetPatientCard)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("GetPatientRegistryCard")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_NOT_FOUND")
            .Produces<PatientRegistryCard>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{patientId:guid}/merge", MergePatients)
            .RequireAuthorization(Policies.PatientConsentDesk)
            .WithName("MergeDuplicatePatient")
            .WithSummary("Merges a desk-registered duplicate (sourcePatientId) into this patient. The source keeps its record and history and points at the target; the tenant's bookings and visits of the source move to the target. Audited and reversible by the TenantAdmin.")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_NOT_FOUND", "PATIENT_MERGE_NOT_ALLOWED", "PATIENT_ALREADY_MERGED")
            .Produces<PatientMergeResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/{guardianPatientId:guid}/dependents", LinkDependent)
            .RequireAuthorization(Policies.PatientConsentDesk)
            .WithName("LinkDependentPatient")
            .WithSummary("Links a dependent (a child, or an adult under legal guardianship) to a guardian the tenant has a file for, after the desk checked the papers. Either links an existing patient of the tenant (dependentPatientId) or registers a new one (newDependent; a child under 18 needs no identity document, and an own national id is validated when given). The guardian then books, pays and reads the dependent's bookings and visits from the guardian's account. Audited.")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_NOT_FOUND", "GUARDIANSHIP_NOT_ELIGIBLE", "DEPENDENT_ALREADY_LINKED", "NATIONAL_ID_INVALID",
                "NATIONAL_ID_ALREADY_EXISTS", "PASSPORT_ALREADY_EXISTS", "IDENTITY_DOCUMENT_REQUIRED", "POSSIBLE_DUPLICATE_PATIENT", "DUPLICATE_RESOURCE",
                "FILE_NOT_FOUND", LegalRecordService.DocumentNotFoundCode, LegalRecordService.VersionOutdatedCode)
            .Produces<DependentLinkResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/{guardianPatientId:guid}/dependents", ListDependents)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("ListDependentPatients")
            .WithSummary("The guardian's open family links, with each dependent's registry card. The guardian must be one of the tenant's patients.")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_NOT_FOUND")
            .Produces<IReadOnlyList<DependentLinkResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{guardianPatientId:guid}/dependents/{dependentPatientId:guid}/end", EndDependentLink)
            .RequireAuthorization(Policies.PatientConsentDesk)
            .WithName("EndDependentLink")
            .WithSummary("Ends a family link (for example a guardianship order that ended); the guardian loses access at once. The link is kept for history. Audited.")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_NOT_FOUND", "DEPENDENT_LINK_NOT_FOUND")
            .Produces<DependentLinkResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        var merges = app.MapGroup("/api/tenant/patient-merges");

        merges.MapGet("/", ListMerges)
            .RequireAuthorization(Policies.PatientConsentDesk)
            .WithName("ListPatientMerges")
            .WithErrorCodes("TENANT_REQUIRED")
            .Produces<PagedResult<PatientMergeResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        merges.MapPost("/{mergeId:guid}/undo", UndoMerge)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("UndoPatientMerge")
            .WithSummary("Undoes a merge: the source patient is separate again and exactly the records the merge moved go back to it.")
            .WithErrorCodes("TENANT_REQUIRED", "PATIENT_MERGE_NOT_FOUND")
            .Produces<PatientMergeResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        app.MapGet("/api/core/patients/me/dependents", GetMyDependents)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("GetMyDependents")
            .WithSummary("The signed-in guardian's dependents (family members the guardian books for): links verified at a front desk and children the guardian added in the app.")
            .Produces<IReadOnlyList<MyDependentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        app.MapPost("/api/core/patients/me/dependents", AddMyDependent)
            .RequireAuthorization(Policies.PatientOnly)
            .WithName("AddMyDependentChild")
            .WithSummary("The signed-in guardian adds a NEW child (under 18) and can book for the child at once. The record has no history and no app account; a national id (validated against the date of birth), or a passport with nationality, is optional. The guardian accepts the health-data processing consent for the child. Anything that may already be registered (the same document, or the same name and date of birth) is refused with DEPENDENT_REQUIRES_DESK_VISIT without naming the other record; an existing record is linked only at a front desk. Accepts client ids. Audited.")
            .WithErrorCodes("FORBIDDEN", "PATIENT_NOT_FOUND", "GUARDIANSHIP_NOT_ELIGIBLE", "NATIONAL_ID_INVALID", "DEPENDENT_REQUIRES_DESK_VISIT", "DUPLICATE_RESOURCE",
                LegalRecordService.DocumentNotFoundCode, LegalRecordService.VersionOutdatedCode)
            .Produces<MyDependentResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> RegisterPatient(
        RegisterDeskPatientRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        PatientIdentityProtector identity,
        LegalRecordService legalRecords,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } staffUserId)
            return TenantRequired(httpContext);

        // An adult needs an identity document; a child without one is registered as a guardian's dependent instead.
        var document = await ResolveDocumentAsync(db, identity, request.NationalId, request.PassportNumber, request.Nationality, request.DateOfBirth, httpContext, ct);
        if (document.Error is not null)
            return document.Error;
        if (!document.HasDocument)
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "A national id, or a passport number with its nationality, is required. A child without one is registered as a dependent of a guardian.",
                code: "IDENTITY_DOCUMENT_REQUIRED",
                traceId: httpContext.TraceIdentifier));
        }

        if (request.Id is { } clientId && await db.Patients.IgnoreQueryFilters().AnyAsync(p => p.Id == clientId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A patient with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        // Every consent text and signed form is checked before anything is written, so a refused request changes nothing.
        var consentError = await ValidateConsentsAsync(db, legalRecords, tenantId, request.HealthDataConsent, request.HistorySharingConsent, httpContext, ct);
        if (consentError is not null)
            return consentError;

        if (document.Existing is { } existing)
        {
            // The person at the desk shows the national id card or passport: the same number and date of birth identify the
            // platform patient, so the tenant opens its file for that patient instead of creating a second record.
            await using (var linkTx = await db.Database.BeginTransactionAsync(ct))
            {
                await PatientFileNumbers.EnsureOpenAsync(db, tenantId, existing.Id, staffUserId, ct);
                var linkedConsents = await RecordConsentsAsync(legalRecords, request.HealthDataConsent, request.HistorySharingConsent, existing.Id, staffUserId, tenantId, ct);
                db.AuditLogs.Add(AuditLog.Create(
                    staffUserId, tenantId, ModuleNames.Core, nameof(Patient), existing.Id.ToString(), AuditActionType.RegisterPatientAtDesk, null,
                    JsonSerializer.Serialize(new { PatientId = existing.Id, LinkedExisting = true, Document = document.Kind, Consents = linkedConsents.Select(c => c.ToString()) })));
                await db.SaveChangesAsync(ct);
                await linkTx.CommitAsync(ct);
                await legalRecords.EvictAfterCommitAsync(existing.UserId, existing.Id, linkedConsents, ct);
            }

            return Results.Ok(new RegisteredPatientResponse((await LoadCardsAsync(db, tenantId, [existing.Id], ct)).Single(), Created: false, LinkedExisting: true));
        }

        var phone = request.PhoneNumber.Trim();
        if (await db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == phone, ct))
            return Results.Conflict(ErrorResponse.Conflict("This phone number is already registered.", code: "PHONE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (email is not null && await db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(email), ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var fullName = request.FullName.Trim();
        if (!request.ConfirmNotDuplicate)
        {
            var candidates = await SameNameAndBirthDateAsync(db, tenantId, fullName, request.DateOfBirth, ct);
            if (candidates.Count > 0)
                return PossibleDuplicate(candidates, httpContext);
        }

        // The account cannot sign in: its password hash belongs to a random secret nobody knows.
        var user = User.CreateDeskRegisteredPatient(Guid.NewGuid(), email, phone, UnusablePasswordHash(passwordHasher), fullName);
        if (request.PreferredLocale is "ar" or "en")
            user.SetPreferredLocale(request.PreferredLocale);
        var patient = Patient.RegisterAtDesk(request.Id, user.Id, tenantId, request.DateOfBirth, request.Gender, request.EmergencyContactName?.Trim(), request.EmergencyContactPhone?.Trim());
        document.ApplyTo(patient);

        IReadOnlyList<ConsentType> consents;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            consents = await AddNewPatientAsync(db, legalRecords, user, patient, request.HealthDataConsent, request.HistorySharingConsent, staffUserId, tenantId, ct);
            db.AuditLogs.Add(AuditLog.Create(
                staffUserId, tenantId, ModuleNames.Core, nameof(Patient), patient.Id.ToString(), AuditActionType.RegisterPatientAtDesk, null,
                JsonSerializer.Serialize(new { PatientId = patient.Id, LinkedExisting = false, request.ConfirmNotDuplicate, Document = document.Kind, Consents = consents.Select(c => c.ToString()) })));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await legalRecords.EvictAfterCommitAsync(user.Id, patient.Id, consents, ct);
        var card = (await LoadCardsAsync(db, tenantId, [patient.Id], ct)).Single();
        return Results.Created($"/api/v1/tenant/patients/{patient.Id}", new RegisteredPatientResponse(card, Created: true, LinkedExisting: false));
    }

    private static async Task<IResult> LinkDependent(
        Guid guardianPatientId,
        LinkDependentRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        PatientIdentityProtector identity,
        LegalRecordService legalRecords,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } staffUserId)
            return TenantRequired(httpContext);

        var guardian = await TenantPatientAsync(db, tenantId, guardianPatientId, ct);
        if (guardian is null)
            return PatientNotFound(httpContext);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (AgeOn(guardian.DateOfBirth, today) < AdultAge)
            return NotEligible("A guardian must be an adult (18 or older).", httpContext);

        if (request.Id is { } linkId && await db.PatientGuardianships.AnyAsync(g => g.Id == linkId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A family link with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        Guid dependentId;
        var createdDependent = false;
        IReadOnlyList<ConsentType> consents = [];
        Guid? dependentUserId = null;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        if (request.DependentPatientId is { } existingId)
        {
            var dependent = await TenantPatientAsync(db, tenantId, existingId, ct);
            if (dependent is null)
                return PatientNotFound(httpContext);
            if (request.Relationship == GuardianRelationship.Parent && AgeOn(dependent.DateOfBirth, today) >= AdultAge)
                return NotEligible("Only a child under 18 is linked to a parent; an adult dependent needs a legal guardian link.", httpContext);
            dependentId = dependent.Id;
        }
        else
        {
            var input = request.NewDependent!;
            var document = await ResolveDocumentAsync(db, identity, input.NationalId, input.PassportNumber, input.Nationality, input.DateOfBirth, httpContext, ct);
            if (document.Error is not null)
                return document.Error;
            if (!document.HasDocument && AgeOn(input.DateOfBirth, today) >= AdultAge)
            {
                return Results.BadRequest(ErrorResponse.BadRequest(
                    "Only a child under 18 is registered without a national id or passport.", code: "IDENTITY_DOCUMENT_REQUIRED", traceId: httpContext.TraceIdentifier));
            }

            if (request.Relationship == GuardianRelationship.Parent && AgeOn(input.DateOfBirth, today) >= AdultAge)
                return NotEligible("Only a child under 18 is linked to a parent; an adult dependent needs a legal guardian link.", httpContext);

            if (input.Id is { } clientId && await db.Patients.IgnoreQueryFilters().AnyAsync(p => p.Id == clientId, ct))
                return Results.Conflict(ErrorResponse.Conflict("A patient with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

            var consentError = await ValidateConsentsAsync(db, legalRecords, tenantId, input.HealthDataConsent, input.HistorySharingConsent, httpContext, ct);
            if (consentError is not null)
                return consentError;

            if (document.Existing is { } existing)
            {
                // The child's own national id or passport names a known patient: that patient becomes the dependent, and
                // the consents the guardian signed are recorded for them.
                await PatientFileNumbers.EnsureOpenAsync(db, tenantId, existing.Id, staffUserId, ct);
                consents = await RecordConsentsAsync(legalRecords, input.HealthDataConsent, input.HistorySharingConsent, existing.Id, staffUserId, tenantId, ct);
                dependentId = existing.Id;
                dependentUserId = existing.UserId;
            }
            else
            {
                var fullName = input.FullName.Trim();
                if (!input.ConfirmNotDuplicate)
                {
                    var candidates = (await SameNameAndBirthDateAsync(db, tenantId, fullName, input.DateOfBirth, ct))
                        .Concat(await SameNameAmongDependentsAsync(db, guardianPatientId, fullName, input.DateOfBirth, ct))
                        .Distinct()
                        .ToList();
                    if (candidates.Count > 0)
                        return PossibleDuplicate(candidates, httpContext);
                }

                // No phone or email of its own: the guardian's account is the contact, and the record cannot sign in.
                var user = User.CreateDeskRegisteredPatient(Guid.NewGuid(), null, null, UnusablePasswordHash(passwordHasher), fullName);
                var patient = Patient.RegisterAtDesk(input.Id, user.Id, tenantId, input.DateOfBirth, input.Gender, null, null);
                document.ApplyTo(patient);
                consents = await AddNewPatientAsync(db, legalRecords, user, patient, input.HealthDataConsent, input.HistorySharingConsent, staffUserId, tenantId, ct);
                db.AuditLogs.Add(AuditLog.Create(
                    staffUserId, tenantId, ModuleNames.Core, nameof(Patient), patient.Id.ToString(), AuditActionType.RegisterPatientAtDesk, null,
                    JsonSerializer.Serialize(new { PatientId = patient.Id, LinkedExisting = false, input.ConfirmNotDuplicate, Document = document.Kind, GuardianPatientId = guardianPatientId, Consents = consents.Select(c => c.ToString()) })));
                dependentId = patient.Id;
                dependentUserId = user.Id;
                createdDependent = true;
            }
        }

        if (dependentId == guardianPatientId)
            return NotEligible("A patient cannot be their own guardian.", httpContext);
        if (await db.PatientGuardianships.AnyAsync(g => g.GuardianPatientId == dependentId && g.DependentPatientId == guardianPatientId && g.EndedAtUtc == null, ct))
            return NotEligible("The dependent is already this patient's guardian.", httpContext);
        if (await db.PatientGuardianships.AnyAsync(g => g.GuardianPatientId == guardianPatientId && g.DependentPatientId == dependentId && g.EndedAtUtc == null, ct))
            return Results.Conflict(ErrorResponse.Conflict("This dependent is already linked to the guardian.", code: "DEPENDENT_ALREADY_LINKED", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var link = PatientGuardianship.LinkAtDesk(request.Id, guardianPatientId, dependentId, request.Relationship, staffUserId, tenantId, now);
        db.PatientGuardianships.Add(link);
        db.AuditLogs.Add(AuditLog.Create(
            staffUserId, tenantId, ModuleNames.Core, nameof(PatientGuardianship), link.Id.ToString(), AuditActionType.LinkDependent, null,
            JsonSerializer.Serialize(new { GuardianPatientId = guardianPatientId, DependentPatientId = dependentId, Relationship = request.Relationship.ToString(), CreatedDependent = createdDependent })));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(ErrorResponse.Conflict("This dependent is already linked to the guardian.", code: "DEPENDENT_ALREADY_LINKED", traceId: httpContext.TraceIdentifier));
        }

        await tx.CommitAsync(ct);
        if (dependentUserId is { } newUserId)
            await legalRecords.EvictAfterCommitAsync(newUserId, dependentId, consents, ct);

        var card = (await LoadCardsAsync(db, tenantId, [dependentId], ct)).Single();
        return Results.Created($"/api/v1/tenant/patients/{guardianPatientId}/dependents", ToLinkResponse(link, card));
    }

    private static async Task<IResult> ListDependents(
        Guid guardianPatientId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId)
            return TenantRequired(httpContext);

        if (await TenantPatientAsync(db, tenantId, guardianPatientId, ct) is null)
            return PatientNotFound(httpContext);

        var links = await db.PatientGuardianships.AsNoTracking()
            .Where(g => g.GuardianPatientId == guardianPatientId && g.EndedAtUtc == null)
            .OrderBy(g => g.VerifiedAtUtc)
            .ToListAsync(ct);
        var cards = (await LoadCardsAsync(db, tenantId, links.Select(l => l.DependentPatientId).ToList(), ct)).ToDictionary(c => c.PatientId);
        return Results.Ok(links.Where(l => cards.ContainsKey(l.DependentPatientId)).Select(l => ToLinkResponse(l, cards[l.DependentPatientId])).ToList());
    }

    private static async Task<IResult> EndDependentLink(
        Guid guardianPatientId,
        Guid dependentPatientId,
        EndDependentLinkRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } staffUserId)
            return TenantRequired(httpContext);

        if (await TenantPatientAsync(db, tenantId, guardianPatientId, ct) is null)
            return PatientNotFound(httpContext);

        var link = await db.PatientGuardianships.FirstOrDefaultAsync(g =>
            g.GuardianPatientId == guardianPatientId && g.DependentPatientId == dependentPatientId && g.EndedAtUtc == null, ct);
        if (link is null)
            return Results.NotFound(ErrorResponse.NotFound("The family link could not be found.", code: "DEPENDENT_LINK_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        link.End(staffUserId, request.Reason.Trim(), now);
        db.AuditLogs.Add(AuditLog.Create(
            staffUserId, tenantId, ModuleNames.Core, nameof(PatientGuardianship), link.Id.ToString(), AuditActionType.EndDependentLink,
            JsonSerializer.Serialize(new { link.GuardianPatientId, link.DependentPatientId, Ended = false }),
            JsonSerializer.Serialize(new { link.GuardianPatientId, link.DependentPatientId, Ended = true }),
            link.EndReason));
        await db.SaveChangesAsync(ct);

        var card = (await LoadCardsAsync(db, tenantId, [dependentPatientId], ct)).SingleOrDefault();
        return Results.Ok(ToLinkResponse(link, card));
    }

    private static async Task<IResult> GetMyDependents(
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } guardianId)
            return Results.Json(ErrorResponse.Forbidden("Only a patient account has dependents.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var rows = await (from g in db.PatientGuardianships.AsNoTracking()
                          join p in db.Patients.AsNoTracking() on g.DependentPatientId equals p.Id
                          join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                          where g.GuardianPatientId == guardianId && g.EndedAtUtc == null
                          orderby p.DateOfBirth
                          select new MyDependentResponse(p.Id, u.FullName, p.DateOfBirth, p.Gender.ToString(), g.Relationship.ToString(), g.VerifiedAtUtc, g.VerifiedByDesk, g.CreatedByGuardian,
                              p.WeightKg > 0 ? p.WeightKg : null, p.WeightRecordedAtUtc))
            .ToListAsync(ct);
        return Results.Ok(rows);
    }

    // Reuses the desk registration's document and duplicate checks, but never names another record to the app: anything
    // that may already be registered sends the guardian to a front desk, where the papers are checked.
    private static async Task<IResult> AddMyDependent(
        AddMyDependentRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        PatientIdentityProtector identity,
        LegalRecordService legalRecords,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } guardianId || currentUser.UserId is not { } guardianUserId)
            return Results.Json(ErrorResponse.Forbidden("Only a patient account adds dependents.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var guardian = await db.Patients.AsNoTracking()
            .Where(p => p.Id == guardianId && p.MergedIntoPatientId == null)
            .Select(p => new { p.DateOfBirth })
            .FirstOrDefaultAsync(ct);
        if (guardian is null)
            return PatientNotFound(httpContext);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (AgeOn(guardian.DateOfBirth, today) < AdultAge)
            return NotEligible("A guardian must be an adult (18 or older).", httpContext);
        if (AgeOn(request.DateOfBirth, today) >= AdultAge)
            return NotEligible("Only a child under 18 is added from the app; an adult dependent is linked at a front desk.", httpContext);

        if ((request.Id is { } clientId && await db.Patients.IgnoreQueryFilters().AnyAsync(p => p.Id == clientId, ct)) ||
            (request.LinkId is { } linkId && await db.PatientGuardianships.AnyAsync(g => g.Id == linkId, ct)))
            return Results.Conflict(ErrorResponse.Conflict("A record with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var document = await ResolveDocumentAsync(db, identity, request.NationalId, request.PassportNumber, request.Nationality, request.DateOfBirth, httpContext, ct);
        if (document.Error is not null && !document.IsAlreadyRegistered)
            return document.Error;
        if (document.IsAlreadyRegistered || document.Existing is not null)
            return NeedsDeskVisit(httpContext);

        await legalRecords.ValidateConsentVersionAsync(ConsentType.HealthDataProcessing, request.HealthDataConsentVersionId, ct);
        if (request.HistorySharingConsentVersionId is { } historyVersionId)
            await legalRecords.ValidateConsentVersionAsync(ConsentType.HistorySharing, historyVersionId, ct);

        var fullName = request.FullName.Trim();
        if ((await SameNameAmongDependentsAsync(db, guardianId, fullName, request.DateOfBirth, ct)).Count > 0 ||
            (await SameNameAndBirthDateWithoutAccountAsync(db, fullName, request.DateOfBirth, ct)).Count > 0)
            return NeedsDeskVisit(httpContext);

        var user = User.CreateDeskRegisteredPatient(Guid.NewGuid(), null, null, UnusablePasswordHash(passwordHasher), fullName);
        var patient = Patient.RegisterByGuardian(request.Id, user.Id, request.DateOfBirth, request.Gender);
        document.ApplyTo(patient);
        var now = DateTimeOffset.UtcNow;
        var link = PatientGuardianship.CreateByGuardian(request.LinkId, guardianId, patient.Id, request.Relationship, guardianUserId, now);
        var context = LegalEndpoints.Context(AcceptanceChannel.PatientApp, request.Locale, request.ClientInfo, httpContext);
        var consents = new List<ConsentType>();

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.Users.Add(user);
            db.Patients.Add(patient);
            db.PatientClinicalSummaries.Add(PatientClinicalSummary.Create(patient.Id));
            await db.SaveChangesAsync(ct);

            await legalRecords.RecordByGuardianInCurrentTransactionAsync(patient.Id, ConsentType.HealthDataProcessing, request.HealthDataConsentVersionId, guardianUserId, context, ct);
            consents.Add(ConsentType.HealthDataProcessing);
            if (request.HistorySharingConsentVersionId is { } historyId)
            {
                await legalRecords.RecordByGuardianInCurrentTransactionAsync(patient.Id, ConsentType.HistorySharing, historyId, guardianUserId, context, ct);
                consents.Add(ConsentType.HistorySharing);
            }

            db.PatientGuardianships.Add(link);
            db.AuditLogs.Add(AuditLog.Create(
                guardianUserId, null, ModuleNames.Core, nameof(PatientGuardianship), link.Id.ToString(), AuditActionType.AddDependentByGuardian, null,
                JsonSerializer.Serialize(new
                {
                    GuardianPatientId = guardianId,
                    DependentPatientId = patient.Id,
                    Relationship = request.Relationship.ToString(),
                    Document = document.Kind,
                    Consents = consents.Select(c => c.ToString())
                })));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await legalRecords.EvictAfterCommitAsync(user.Id, patient.Id, consents, ct);
        return Results.Created("/api/v1/core/patients/me/dependents",
            new MyDependentResponse(patient.Id, fullName, patient.DateOfBirth, patient.Gender.ToString(), link.Relationship.ToString(), link.VerifiedAtUtc, false, true));
    }

    private static async Task<IResult> SearchPatients(
        string? q,
        string? nationality,
        int? pageNumber,
        int? pageSize,
        ICurrentUserService currentUser,
        CoreDbContext db,
        PatientIdentityProtector identity,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } userId)
            return TenantRequired(httpContext);

        // A name needs at least 2 characters; a file number may be a single digit.
        var query = (q ?? string.Empty).Trim();
        if (query.Length == 0 || query.Length > 100 || (query.Length < 2 && !query.All(char.IsDigit)))
            return SearchValidation("q", "The search text must have 2 to 100 characters (a file number may be shorter).", httpContext);

        var passportNationality = string.IsNullOrWhiteSpace(nationality) ? null : PatientIdentityProtector.NormalizeNationality(nationality);
        if (passportNationality is not null && !PatientIdentityProtector.IsForeignNationality(passportNationality))
            return SearchValidation("nationality", "Nationality must be an ISO 3166-1 two-letter country code other than EG.", httpContext);

        var paging = new PagedRequest { PageNumber = pageNumber ?? 1, PageSize = Math.Clamp(pageSize ?? 20, 1, 50) };
        var digits = PatientIdentityRules.DigitsOnly(query);
        var isDigitsOnly = digits.Length == query.Replace(" ", string.Empty).TrimStart('+').Length;

        List<Guid> ids;
        string kind;
        var withDependents = false;
        if (passportNationality is not null)
        {
            kind = "Passport";
            var hash = identity.PassportHash(passportNationality, PatientIdentityProtector.Normalize(query));
            ids = await db.Patients.AsNoTracking().Where(p => p.PassportNumberHash == hash).Select(p => p.Id).ToListAsync(ct);
            withDependents = true;
        }
        else if (isDigitsOnly && digits.Length == 14)
        {
            kind = "NationalId";
            var hash = identity.NationalIdHash(digits);
            ids = await db.Patients.AsNoTracking().Where(p => p.NationalIdHash == hash).Select(p => p.Id).ToListAsync(ct);
            withDependents = true;
        }
        else if (isDigitsOnly && (query.StartsWith('+') || digits.Length is >= 10 and <= 13))
        {
            kind = "Phone";
            var phones = PatientIdentityRules.PhoneCandidates(query);
            ids = await (from u in db.Users.AsNoTracking()
                         join p in db.Patients.AsNoTracking() on u.Id equals p.UserId
                         where phones.Contains(u.PhoneNumber)
                         select p.Id).ToListAsync(ct);
        }
        else if (isDigitsOnly && digits.Length <= 9 && long.TryParse(digits, out var fileNumber))
        {
            kind = "FileNumber";
            ids = await db.PatientFileNumbers.AsNoTracking()
                .Where(f => f.TenantId == tenantId && f.Number == fileNumber)
                .Select(f => f.PatientId)
                .ToListAsync(ct);
        }
        else
        {
            kind = "Name";
            var pattern = "%" + query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            ids = await (from f in db.PatientFileNumbers.AsNoTracking()
                         join p in db.Patients.AsNoTracking() on f.PatientId equals p.Id
                         join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                         where f.TenantId == tenantId && p.MergedIntoPatientId == null && EF.Functions.ILike(u.FullName, pattern)
                         orderby u.FullName, f.Number
                         select p.Id).Take(500).ToListAsync(ct);
        }

        // A merged record answers with the patient it was merged into.
        var resolved = (await ResolveMergedAsync(db, ids, ct)).ToList();

        // The guardian's document identifies the family: the guardian's dependents (children without a document) follow.
        if (withDependents && resolved.Count > 0)
        {
            var dependents = await db.PatientGuardianships.AsNoTracking()
                .Where(g => resolved.Contains(g.GuardianPatientId) && g.VerifiedByDesk && g.EndedAtUtc == null)
                .Select(g => g.DependentPatientId)
                .ToListAsync(ct);
            resolved = resolved.Concat(dependents).Distinct().ToList();
        }

        var cards = await LoadCardsAsync(db, tenantId, resolved, ct);
        var ordered = cards.OrderByDescending(c => c.KnownToTenant).ThenBy(c => c.FullName, StringComparer.CurrentCultureIgnoreCase).ToList();
        var page = ordered.Skip((paging.PageNumber - 1) * paging.PageSize).Take(paging.PageSize).ToList();

        // The search text may itself be a national id, passport number or phone, so only its kind and the patients shown
        // are recorded.
        db.AuditLogs.Add(AuditLog.Create(
            userId, tenantId, ModuleNames.Core, "PatientRegistry", tenantId.ToString(), AuditActionType.SearchPatients, null,
            JsonSerializer.Serialize(new { Kind = kind, ResultCount = ordered.Count, PatientIds = page.Select(c => c.PatientId) })));
        await db.SaveChangesAsync(ct);

        return Results.Ok(PagedResult<PatientRegistryCard>.Create(page, ordered.Count, paging.PageNumber, paging.PageSize));
    }

    private static async Task<IResult> GetPatientCard(
        Guid patientId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId)
            return TenantRequired(httpContext);

        var card = (await LoadCardsAsync(db, tenantId, [patientId], ct)).SingleOrDefault();
        return card is { KnownToTenant: true }
            ? Results.Ok(card)
            : PatientNotFound(httpContext);
    }

    private static async Task<IResult> GetDuplicates(
        int? pageNumber,
        int? pageSize,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId)
            return TenantRequired(httpContext);

        var paging = new PagedRequest { PageNumber = pageNumber ?? 1, PageSize = Math.Clamp(pageSize ?? 20, 1, 50) };

        // Only birth dates shared by two or more of the tenant's patients are loaded; names are compared in memory after
        // normalization (Arabic letter variants cannot be compared by the database collation).
        var tenantPatients =
            from f in db.PatientFileNumbers.AsNoTracking()
            join p in db.Patients.AsNoTracking() on f.PatientId equals p.Id
            where f.TenantId == tenantId && p.MergedIntoPatientId == null
            select p;
        var sharedDates = tenantPatients.GroupBy(p => p.DateOfBirth).Where(g => g.Count() > 1).Select(g => g.Key);

        var rows = await (from p in tenantPatients
                          join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                          where sharedDates.Contains(p.DateOfBirth)
                          select new { p.Id, u.FullName, p.DateOfBirth })
            .Take(20_000)
            .ToListAsync(ct);

        var groups = rows
            .GroupBy(r => (r.DateOfBirth, Name: PatientIdentityRules.NormalizeName(r.FullName)))
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key.Name, StringComparer.Ordinal)
            .ThenBy(g => g.Key.DateOfBirth)
            .ToList();

        var pageGroups = groups.Skip((paging.PageNumber - 1) * paging.PageSize).Take(paging.PageSize).ToList();
        var cards = (await LoadCardsAsync(db, tenantId, pageGroups.SelectMany(g => g.Select(r => r.Id)).ToList(), ct)).ToDictionary(c => c.PatientId);
        var items = pageGroups
            .Select(g => new DuplicatePatientGroup("NameAndDateOfBirth", g.Select(r => cards[r.Id]).OrderBy(c => c.FileNumber).ToList()))
            .ToList();

        return Results.Ok(PagedResult<DuplicatePatientGroup>.Create(items, groups.Count, paging.PageNumber, paging.PageSize));
    }

    private static async Task<IResult> MergePatients(
        Guid patientId,
        MergePatientsRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IOpenAdmissionReader openAdmissions,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } staffUserId)
            return TenantRequired(httpContext);

        var targetId = patientId;
        var sourceId = request.SourcePatientId;
        var target = await db.Patients.FirstOrDefaultAsync(p => p.Id == targetId, ct);
        var source = await db.Patients.FirstOrDefaultAsync(p => p.Id == sourceId, ct);
        var known = await db.PatientFileNumbers.AsNoTracking()
            .Where(f => f.TenantId == tenantId && (f.PatientId == targetId || f.PatientId == sourceId))
            .Select(f => f.PatientId)
            .ToListAsync(ct);
        if (target is null || source is null || !known.Contains(targetId) || !known.Contains(sourceId))
            return PatientNotFound(httpContext);

        if (source.MergedIntoPatientId is not null || target.MergedIntoPatientId is not null)
            return Results.Conflict(ErrorResponse.Conflict("One of the patients was already merged into another patient.", code: "PATIENT_ALREADY_MERGED", traceId: httpContext.TraceIdentifier));

        // Patients are platform-wide. Only a record this tenant created at its desk, that never signed in to the app and that
        // no other tenant has a file for, is this tenant's to merge; anything else changes another party's data and is a
        // platform (Core identity) decision.
        var sourceIsDeskOnly = await db.Users.AsNoTracking().AnyAsync(u => u.Id == source.UserId && u.IsDeskRegistered, ct);
        var sourceElsewhere = await db.PatientFileNumbers.AsNoTracking().AnyAsync(f => f.PatientId == sourceId && f.TenantId != tenantId, ct);
        if (sourceId == targetId || source.RegisteredByTenantId != tenantId || !sourceIsDeskOnly || sourceElsewhere)
        {
            return Results.Conflict(ErrorResponse.Conflict(
                "Only a desk-registered patient without an app account, registered by this tenant and known to no other tenant, can be merged into another patient.",
                code: "PATIENT_MERGE_NOT_ALLOWED",
                traceId: httpContext.TraceIdentifier));
        }

        // Inpatient keeps one open admission per patient, so when both records are in hospital the duplicate's open
        // admission stays on the duplicate. The set is fixed here and carried in the event, so Inpatient and Accounting
        // keep the same admissions (and their charges) on the duplicate; the desk is told in the response.
        var warnings = new List<string>();
        IReadOnlyList<Guid> keptAdmissionIds = [];
        var sourceOpenAdmissions = await openAdmissions.GetOpenAdmissionIdsAsync(tenantId, sourceId, ct);
        if (sourceOpenAdmissions.Count > 0 && (await openAdmissions.GetOpenAdmissionIdsAsync(tenantId, targetId, ct)).Count > 0)
        {
            keptAdmissionIds = sourceOpenAdmissions;
            warnings.Add(SourceOpenAdmissionKeptWarning);
        }

        var now = DateTimeOffset.UtcNow;
        var merge = PatientMerge.Create(tenantId, sourceId, targetId, request.Reason.Trim(), staffUserId, now);
        source.MarkMergedInto(targetId, now);
        db.PatientMerges.Add(merge);
        db.AuditLogs.Add(AuditLog.Create(
            staffUserId, tenantId, ModuleNames.Core, nameof(PatientMerge), merge.Id.ToString(), AuditActionType.MergePatients,
            JsonSerializer.Serialize(new { SourcePatientId = sourceId, MergedIntoPatientId = (Guid?)null }),
            JsonSerializer.Serialize(new { SourcePatientId = sourceId, TargetPatientId = targetId }),
            merge.Reason));
        db.AddIntegrationEvent(new PatientsMergedIntegrationEvent(merge.Id, tenantId, sourceId, targetId, staffUserId, now, keptAdmissionIds));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(ErrorResponse.Conflict("The patient was already merged into another patient.", code: "PATIENT_ALREADY_MERGED", traceId: httpContext.TraceIdentifier));
        }

        await events.FlushPendingAsync(ct);
        return Results.Ok(ToResponse(merge) with { Warnings = warnings });
    }

    private static async Task<IResult> ListMerges(
        int? pageNumber,
        int? pageSize,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId)
            return TenantRequired(httpContext);

        var page = await db.PatientMerges.AsNoTracking()
            .Where(m => m.TenantId == tenantId)
            .OrderByDescending(m => m.MergedAtUtc)
            .ThenBy(m => m.Id)
            .ToPagedResultAsync(new OptionalPaging { PageNumber = pageNumber, PageSize = pageSize }, ct);
        return Results.Ok(PagedResult<PatientMergeResponse>.Create(page.Items.Select(ToResponse).ToList(), page.TotalCount, page.PageNumber, page.PageSize));
    }

    private static async Task<IResult> UndoMerge(
        Guid mergeId,
        UndoPatientMergeRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } adminUserId)
            return TenantRequired(httpContext);

        var merge = await db.PatientMerges.FirstOrDefaultAsync(m => m.Id == mergeId && m.TenantId == tenantId && m.UndoneAtUtc == null, ct);
        if (merge is null)
            return Results.NotFound(ErrorResponse.NotFound("The patient merge could not be found.", code: "PATIENT_MERGE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var source = await db.Patients.FirstAsync(p => p.Id == merge.SourcePatientId, ct);
        var now = DateTimeOffset.UtcNow;
        merge.Undo(adminUserId, request.Reason.Trim(), now);
        source.ClearMerge(now);
        db.AuditLogs.Add(AuditLog.Create(
            adminUserId, tenantId, ModuleNames.Core, nameof(PatientMerge), merge.Id.ToString(), AuditActionType.UndoPatientMerge,
            JsonSerializer.Serialize(new { merge.SourcePatientId, MergedIntoPatientId = merge.TargetPatientId }),
            JsonSerializer.Serialize(new { merge.SourcePatientId, MergedIntoPatientId = (Guid?)null }),
            merge.UndoReason));
        db.AddIntegrationEvent(new PatientMergeUndoneIntegrationEvent(merge.Id, tenantId, merge.SourcePatientId, merge.TargetPatientId, adminUserId, now));
        await db.SaveChangesAsync(ct);
        await events.FlushPendingAsync(ct);

        return Results.Ok(ToResponse(merge));
    }

    internal static async Task<IReadOnlyList<Guid>> ResolveMergedAsync(CoreDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
            return [];

        var merged = await db.Patients.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.MergedIntoPatientId != null)
            .ToDictionaryAsync(p => p.Id, p => p.MergedIntoPatientId!.Value, ct);
        return ids.Select(id => merged.GetValueOrDefault(id, id)).Distinct().ToList();
    }

    // Patients the tenant has a file for show the full phone (the desk calls them); others, found only by an exact phone,
    // national id or passport, are masked. Identity numbers are always masked and never decrypted here.
    internal static async Task<IReadOnlyList<PatientRegistryCard>> LoadCardsAsync(CoreDbContext db, Guid tenantId, IReadOnlyCollection<Guid> patientIds, CancellationToken ct)
    {
        if (patientIds.Count == 0)
            return [];

        var ids = patientIds.Distinct().ToArray();
        var rows = await (from p in db.Patients.AsNoTracking()
                          join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                          where ids.Contains(p.Id)
                          select new
                          {
                              p.Id,
                              u.FullName,
                              u.PhoneNumber,
                              p.NationalIdLast4,
                              p.Nationality,
                              p.PassportNumberLast4,
                              p.DateOfBirth,
                              p.Gender,
                              u.IsDeskRegistered,
                              p.RegisteredByTenantId,
                              p.MergedIntoPatientId,
                              FileNumber = db.PatientFileNumbers.Where(f => f.TenantId == tenantId && f.PatientId == p.Id).Select(f => (long?)f.Number).FirstOrDefault()
                          })
            .ToListAsync(ct);

        var guardians = (await db.PatientGuardianships.AsNoTracking()
                .Where(g => ids.Contains(g.DependentPatientId) && g.VerifiedByDesk && g.EndedAtUtc == null)
                .Select(g => new { g.DependentPatientId, g.GuardianPatientId })
                .ToListAsync(ct))
            .ToLookup(g => g.DependentPatientId, g => g.GuardianPatientId);

        return rows.Select(r => new PatientRegistryCard(
                r.Id,
                r.FullName,
                r.FileNumber,
                User.IsPlaceholderPhone(r.PhoneNumber) ? null : r.FileNumber is null ? PatientIdentityRules.MaskPhone(r.PhoneNumber) : r.PhoneNumber,
                PatientIdentityProtector.MaskNationalId(r.NationalIdLast4),
                r.DateOfBirth,
                r.Gender.ToString(),
                r.FileNumber is not null,
                !r.IsDeskRegistered,
                r.RegisteredByTenantId == tenantId,
                r.MergedIntoPatientId,
                r.Nationality,
                PatientIdentityProtector.MaskPassport(r.PassportNumberLast4),
                guardians[r.Id].ToList()))
            .ToList();
    }

    // The document sent at registration: its validity against the date of birth, and the platform patient it already
    // belongs to (same document and date of birth: link) or a conflict (same document, another date of birth).
    private sealed record IdentityDocument(
        IResult? Error,
        string Kind,
        ProtectedIdentifier? NationalId,
        string? Nationality,
        ProtectedIdentifier? Passport,
        ExistingPatient? Existing,
        bool IsAlreadyRegistered = false)
    {
        public bool HasDocument => NationalId is not null || Passport is not null;

        public void ApplyTo(Patient patient)
        {
            if (NationalId is not null)
                patient.SetNationalId(NationalId);
            if (Passport is not null)
                patient.SetPassport(Nationality!, Passport);
        }
    }

    private sealed record ExistingPatient(Guid Id, Guid UserId);

    private static async Task<IdentityDocument> ResolveDocumentAsync(
        CoreDbContext db,
        PatientIdentityProtector identity,
        string? nationalIdRaw,
        string? passportRaw,
        string? nationalityRaw,
        DateOnly dateOfBirth,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(nationalIdRaw))
        {
            var nationalId = PatientIdentityRules.DigitsOnly(nationalIdRaw);
            if (!PatientIdentityRules.IsValidEgyptianNationalId(nationalId, dateOfBirth))
            {
                return new IdentityDocument(
                    Results.BadRequest(ErrorResponse.BadRequest("The national id is not valid or does not match the date of birth.", code: "NATIONAL_ID_INVALID", traceId: httpContext.TraceIdentifier)),
                    "NationalId", null, null, null, null);
            }

            var hash = identity.NationalIdHash(nationalId);
            var match = await db.Patients.AsNoTracking()
                .Where(p => p.NationalIdHash == hash)
                .Select(p => new { p.Id, p.UserId, p.DateOfBirth, p.MergedIntoPatientId })
                .FirstOrDefaultAsync(ct);
            if (match is not null && (match.DateOfBirth != dateOfBirth || match.MergedIntoPatientId is not null))
            {
                return new IdentityDocument(
                    Results.Conflict(ErrorResponse.Conflict("This national ID is already registered.", code: "NATIONAL_ID_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier)),
                    "NationalId", null, null, null, null, IsAlreadyRegistered: true);
            }

            return new IdentityDocument(null, "NationalId", identity.ProtectNationalId(nationalId), null, null,
                match is null ? null : new ExistingPatient(match.Id, match.UserId));
        }

        if (!string.IsNullOrWhiteSpace(passportRaw))
        {
            var nationality = PatientIdentityProtector.NormalizeNationality(nationalityRaw);
            var number = PatientIdentityProtector.Normalize(passportRaw);
            var hash = identity.PassportHash(nationality, number);
            var match = await db.Patients.AsNoTracking()
                .Where(p => p.PassportNumberHash == hash)
                .Select(p => new { p.Id, p.UserId, p.DateOfBirth, p.MergedIntoPatientId })
                .FirstOrDefaultAsync(ct);
            if (match is not null && (match.DateOfBirth != dateOfBirth || match.MergedIntoPatientId is not null))
            {
                return new IdentityDocument(
                    Results.Conflict(ErrorResponse.Conflict("This passport number is already registered for this nationality.", code: "PASSPORT_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier)),
                    "Passport", null, null, null, null, IsAlreadyRegistered: true);
            }

            return new IdentityDocument(null, "Passport", null, nationality, identity.ProtectPassport(nationality, number),
                match is null ? null : new ExistingPatient(match.Id, match.UserId));
        }

        return new IdentityDocument(null, "None", null, null, null, null);
    }

    private static async Task<IResult?> ValidateConsentsAsync(
        CoreDbContext db, LegalRecordService legalRecords, Guid tenantId, DeskConsentInput health, DeskConsentInput? history, HttpContext httpContext, CancellationToken ct)
    {
        await legalRecords.ValidateConsentVersionAsync(ConsentType.HealthDataProcessing, health.DocumentVersionId, ct);
        if (history is not null)
            await legalRecords.ValidateConsentVersionAsync(ConsentType.HistorySharing, history.DocumentVersionId, ct);
        foreach (var fileId in new[] { health.SignedFormFileId, history?.SignedFormFileId }.OfType<Guid>())
        {
            if (!await IsReadyTenantFileAsync(db, tenantId, fileId, ct))
                return Results.NotFound(ErrorResponse.NotFound("The signed form scan could not be found in this tenant's files.", code: "FILE_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        return null;
    }

    // Must run inside the caller's transaction.
    private static async Task<IReadOnlyList<ConsentType>> AddNewPatientAsync(
        CoreDbContext db, LegalRecordService legalRecords, User user, Patient patient, DeskConsentInput health, DeskConsentInput? history,
        Guid staffUserId, Guid tenantId, CancellationToken ct)
    {
        db.Users.Add(user);
        db.Patients.Add(patient);
        db.PatientClinicalSummaries.Add(PatientClinicalSummary.Create(patient.Id));
        await db.SaveChangesAsync(ct);

        await PatientFileNumbers.EnsureOpenAsync(db, tenantId, patient.Id, staffUserId, ct);
        return await RecordConsentsAsync(legalRecords, health, history, patient.Id, staffUserId, tenantId, ct);
    }

    private static async Task<IReadOnlyList<ConsentType>> RecordConsentsAsync(
        LegalRecordService legalRecords, DeskConsentInput health, DeskConsentInput? history, Guid patientId, Guid staffUserId, Guid tenantId, CancellationToken ct)
    {
        var recorded = new List<ConsentType>();
        await legalRecords.RecordSignedInCurrentTransactionAsync(health.Id, patientId, ConsentType.HealthDataProcessing, health.DocumentVersionId, staffUserId, tenantId, health.SignedFormFileId, health.PaperReference, ct);
        recorded.Add(ConsentType.HealthDataProcessing);

        if (history is not null)
        {
            await legalRecords.RecordSignedInCurrentTransactionAsync(history.Id, patientId, ConsentType.HistorySharing, history.DocumentVersionId, staffUserId, tenantId, history.SignedFormFileId, history.PaperReference, ct);
            recorded.Add(ConsentType.HistorySharing);
        }

        return recorded;
    }

    private static async Task<List<Guid>> SameNameAndBirthDateAsync(CoreDbContext db, Guid tenantId, string fullName, DateOnly dateOfBirth, CancellationToken ct)
    {
        var normalized = PatientIdentityRules.NormalizeName(fullName);
        var sameDate = await (from f in db.PatientFileNumbers.AsNoTracking()
                              join p in db.Patients.AsNoTracking() on f.PatientId equals p.Id
                              join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                              where f.TenantId == tenantId && p.DateOfBirth == dateOfBirth && p.MergedIntoPatientId == null
                              select new { p.Id, u.FullName })
            .ToListAsync(ct);
        return sameDate.Where(r => PatientIdentityRules.NormalizeName(r.FullName) == normalized).Select(r => r.Id).ToList();
    }

    // A child is identified through the guardian, so the same name and birth date among the guardian's dependents (linked
    // at any tenant) is a likely duplicate as well.
    private static async Task<List<Guid>> SameNameAmongDependentsAsync(CoreDbContext db, Guid guardianPatientId, string fullName, DateOnly dateOfBirth, CancellationToken ct)
    {
        var normalized = PatientIdentityRules.NormalizeName(fullName);
        var sameDate = await (from g in db.PatientGuardianships.AsNoTracking()
                              join p in db.Patients.AsNoTracking() on g.DependentPatientId equals p.Id
                              join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                              where g.GuardianPatientId == guardianPatientId && g.EndedAtUtc == null && p.DateOfBirth == dateOfBirth && p.MergedIntoPatientId == null
                              select new { p.Id, u.FullName })
            .ToListAsync(ct);
        return sameDate.Where(r => PatientIdentityRules.NormalizeName(r.FullName) == normalized).Select(r => r.Id).ToList();
    }

    // A record without an app account (desk-registered, or a child added by another guardian) with the same name and birth
    // date anywhere on the platform is probably this child already registered elsewhere.
    private static async Task<List<Guid>> SameNameAndBirthDateWithoutAccountAsync(CoreDbContext db, string fullName, DateOnly dateOfBirth, CancellationToken ct)
    {
        var normalized = PatientIdentityRules.NormalizeName(fullName);
        var sameDate = await (from p in db.Patients.AsNoTracking()
                              join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                              where p.DateOfBirth == dateOfBirth && u.IsDeskRegistered && p.MergedIntoPatientId == null
                              select new { p.Id, u.FullName })
            .ToListAsync(ct);
        return sameDate.Where(r => PatientIdentityRules.NormalizeName(r.FullName) == normalized).Select(r => r.Id).ToList();
    }

    private static IResult NeedsDeskVisit(HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict(
            "This child may already be registered. Visit a front desk with the birth certificate to link the child to your account.",
            code: "DEPENDENT_REQUIRES_DESK_VISIT",
            traceId: httpContext.TraceIdentifier));

    // A patient this tenant has a file for and that is not merged away.
    private static Task<Patient?> TenantPatientAsync(CoreDbContext db, Guid tenantId, Guid patientId, CancellationToken ct)
        => db.Patients.AsNoTracking()
            .Where(p => p.Id == patientId && p.MergedIntoPatientId == null &&
                        db.PatientFileNumbers.Any(f => f.TenantId == tenantId && f.PatientId == p.Id))
            .FirstOrDefaultAsync(ct);

    private static int AgeOn(DateOnly dateOfBirth, DateOnly day)
    {
        var age = day.Year - dateOfBirth.Year;
        return dateOfBirth > day.AddYears(-age) ? age - 1 : age;
    }

    private static string UnusablePasswordHash(IPasswordHasher passwordHasher)
        => passwordHasher.Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    private static Task<bool> IsReadyTenantFileAsync(CoreDbContext db, Guid tenantId, Guid fileId, CancellationToken ct)
        => db.StoredFiles.AsNoTracking().AnyAsync(f => f.Id == fileId &&
                                                       f.PartitionKind == StoragePartitionKind.Tenant &&
                                                       f.PartitionId == tenantId &&
                                                       f.Status == MediaFileStatus.Ready, ct);

    private static DependentLinkResponse ToLinkResponse(PatientGuardianship link, PatientRegistryCard? dependent)
        => new(link.Id, link.GuardianPatientId, link.DependentPatientId, link.Relationship.ToString(), link.VerifiedByDesk, link.VerifiedAtUtc,
            link.EndedAtUtc, link.EndReason, dependent);

    private static PatientMergeResponse ToResponse(PatientMerge m)
        => new(m.Id, m.SourcePatientId, m.TargetPatientId, m.Reason, m.MergedByUserId, m.MergedAtUtc, m.UndoneByUserId, m.UndoneAtUtc, m.UndoReason, m.IsActive);

    private static Guid? TenantOf(ICurrentUserService currentUser)
        => currentUser.TenantId is { } tenantId && tenantId != Guid.Empty ? tenantId : null;

    private static IResult TenantRequired(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("Tenant context is missing for this account.", code: "TENANT_REQUIRED", traceId: httpContext.TraceIdentifier));

    private static IResult PatientNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("Patient profile could not be found.", code: "PATIENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult NotEligible(string message, HttpContext httpContext)
        => Results.Conflict(ErrorResponse.Conflict(message, code: "GUARDIANSHIP_NOT_ELIGIBLE", traceId: httpContext.TraceIdentifier));

    private static IResult PossibleDuplicate(IReadOnlyList<Guid> candidates, HttpContext httpContext)
        => Results.Conflict(new ErrorResponse(
            false,
            StatusCodes.Status409Conflict,
            "POSSIBLE_DUPLICATE_PATIENT",
            "A patient of this tenant (or of this family) has the same name and date of birth. Check the listed patients, or resend with confirmNotDuplicate.",
            new Dictionary<string, string[]> { ["candidatePatientIds"] = candidates.Select(id => id.ToString()).ToArray() },
            httpContext.TraceIdentifier));

    private static IResult SearchValidation(string field, string message, HttpContext httpContext)
        => Results.BadRequest(new ErrorResponse(false, StatusCodes.Status400BadRequest, "VALIDATION_ERROR", "One or more validation errors occurred.",
            new Dictionary<string, string[]> { [field] = [message] }, httpContext.TraceIdentifier));

    // Id is an optional client-generated consent id (offline desk). One of SignedFormFileId (a Ready file in the tenant's
    // storage partition) or PaperReference is required.
    public sealed record DeskConsentInput(Guid DocumentVersionId, string? PaperReference = null, Guid? SignedFormFileId = null, Guid? Id = null);

    // An Egyptian sends NationalId; a foreign patient sends PassportNumber and Nationality (ISO 3166-1 alpha-2) instead.
    public sealed record RegisterDeskPatientRequest(
        string FullName,
        string PhoneNumber,
        string? NationalId,
        DateOnly DateOfBirth,
        Gender Gender,
        DeskConsentInput HealthDataConsent,
        DeskConsentInput? HistorySharingConsent = null,
        string? Email = null,
        string? EmergencyContactName = null,
        string? EmergencyContactPhone = null,
        string? PreferredLocale = null,
        bool ConfirmNotDuplicate = false,
        Guid? Id = null,
        string? PassportNumber = null,
        string? Nationality = null);

    // The consents are signed by the guardian at the desk on the dependent's behalf. A child under 18 needs no identity
    // document; one given is validated (a national id against the date of birth).
    public sealed record NewDependentInput(
        string FullName,
        DateOnly DateOfBirth,
        Gender Gender,
        DeskConsentInput HealthDataConsent,
        DeskConsentInput? HistorySharingConsent = null,
        string? NationalId = null,
        string? PassportNumber = null,
        string? Nationality = null,
        bool ConfirmNotDuplicate = false,
        Guid? Id = null);

    // Either DependentPatientId (an existing patient of the tenant) or NewDependent. Id is an optional client id of the link.
    public sealed record LinkDependentRequest(
        GuardianRelationship Relationship,
        Guid? DependentPatientId = null,
        NewDependentInput? NewDependent = null,
        Guid? Id = null);

    public sealed record EndDependentLinkRequest(string Reason);

    public sealed record DependentLinkResponse(
        Guid Id,
        Guid GuardianPatientId,
        Guid DependentPatientId,
        string Relationship,
        bool VerifiedByDesk,
        DateTimeOffset VerifiedAtUtc,
        DateTimeOffset? EndedAtUtc,
        string? EndReason,
        PatientRegistryCard? Dependent);

    // VerifiedByDesk: linked at a front desk after the papers were checked; CreatedByGuardian: a child the guardian added
    // in the app. LastWeightKg is offered for confirmation on a consultation request; LastWeightRecordedAtUtc is set when a
    // guardian recorded it on an earlier request.
    public sealed record MyDependentResponse(
        Guid PatientId,
        string FullName,
        DateOnly DateOfBirth,
        string Gender,
        string Relationship,
        DateTimeOffset LinkedAtUtc,
        bool VerifiedByDesk = true,
        bool CreatedByGuardian = false,
        decimal? LastWeightKg = null,
        DateTimeOffset? LastWeightRecordedAtUtc = null);

    // The guardian adds a new child from the app. Id (the child's patient id) and LinkId are optional client ids. The
    // guardian accepts the current health-data processing consent text (and optionally history sharing) for the child.
    public sealed record AddMyDependentRequest(
        string FullName,
        DateOnly DateOfBirth,
        Gender Gender,
        GuardianRelationship Relationship,
        Guid HealthDataConsentVersionId,
        Guid? HistorySharingConsentVersionId = null,
        string? NationalId = null,
        string? PassportNumber = null,
        string? Nationality = null,
        Guid? Id = null,
        Guid? LinkId = null,
        string? Locale = null,
        string? ClientInfo = null);

    // Phone is null for a dependent registered without a phone of its own. MaskedNationalId and MaskedPassportNumber are
    // null when the patient has no such document; GuardianPatientIds lists the open family links of a dependent.
    public sealed record PatientRegistryCard(
        Guid PatientId,
        string FullName,
        long? FileNumber,
        string? Phone,
        string? MaskedNationalId,
        DateOnly DateOfBirth,
        string Gender,
        bool KnownToTenant,
        bool HasAppAccount,
        bool RegisteredByThisTenant,
        Guid? MergedIntoPatientId,
        string? Nationality = null,
        string? MaskedPassportNumber = null,
        IReadOnlyList<Guid>? GuardianPatientIds = null);

    public sealed record RegisteredPatientResponse(PatientRegistryCard Patient, bool Created, bool LinkedExisting);

    public sealed record DuplicatePatientGroup(string MatchReason, IReadOnlyList<PatientRegistryCard> Patients);

    public sealed record MergePatientsRequest(Guid SourcePatientId, string Reason);

    public sealed record UndoPatientMergeRequest(string Reason);

    public sealed record PatientMergeResponse(
        Guid Id,
        Guid SourcePatientId,
        Guid TargetPatientId,
        string Reason,
        Guid MergedByUserId,
        DateTimeOffset MergedAtUtc,
        Guid? UndoneByUserId,
        DateTimeOffset? UndoneAtUtc,
        string? UndoReason,
        bool IsActive,
        IReadOnlyList<string>? Warnings = null);

    // Set on the merge response when both patients are in hospital at the tenant: the duplicate's open admission (and its
    // chart, deposits and charges) stays on the duplicate until the desk discharges or cancels one of the two admissions.
    public const string SourceOpenAdmissionKeptWarning = "SOURCE_OPEN_ADMISSION_KEPT";
}
