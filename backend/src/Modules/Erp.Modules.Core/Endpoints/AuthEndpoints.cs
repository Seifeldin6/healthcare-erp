using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Legal;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.Modules.Core.Services.Sessions;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.Core.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Auth responses carry access and refresh tokens, which must never be stored for idempotent replay.
        var group = app.MapGroup("/api/core/auth").WithoutIdempotency();

        group.MapPost("/register-patient", RegisterPatient)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("RegisterPatient")
            .WithErrorCodes("EMAIL_ALREADY_EXISTS", "NATIONAL_ID_ALREADY_EXISTS", "PASSPORT_ALREADY_EXISTS", "LEGAL_DOCUMENT_NOT_FOUND", "LEGAL_VERSION_OUTDATED")
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<RegisterPatientResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/register-staff", RegisterStaff)
            .RequireAuthorization(Policies.HospitalAdmin)
            .RequireLegalAcceptance()
            .WithName("RegisterStaff")
            .WithErrorCodes("TENANT_REQUIRED", "TENANT_NOT_FOUND", "EMAIL_ALREADY_EXISTS", "PHONE_ALREADY_EXISTS")
            .Produces<RegisterStaffResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/login", Login)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("Login")
            .WithErrorCodes("INVALID_CREDENTIALS", "ACCOUNT_DEACTIVATED", "TENANT_DEACTIVATED", "LOGIN_LOCKED", "DEVICE_KEY_INVALID", "DEVICE_REVOKED", "DEVICE_TENANT_MISMATCH", "DEVICE_NOT_FOR_SIGN_IN", "BRANCH_NOT_FOUND")
            .Produces<LoginResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/select-branch", SelectBranch)
            .RequireAuthorization()
            .WithName("SelectBranch")
            .WithSummary("Starts the branch session of tenant staff who signed in without a branch, or switches branch on an unregistered device; returns a new access token.")
            .WithErrorCodes("BRANCH_NOT_FOUND", "BRANCH_SWITCH_NOT_ALLOWED", "FORBIDDEN")
            .Produces<SelectBranchResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/refresh", Refresh)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("RefreshToken")
            .WithErrorCodes("INVALID_REFRESH_TOKEN", "ACCOUNT_DEACTIVATED", "TENANT_DEACTIVATED")
            .Produces<RefreshResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", Logout)
            .RequireAuthorization()
            .WithName("Logout")
            .Produces<LogoutResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<IResult> RegisterPatient(
        RegisterPatientRequest request,
        CoreDbContext db,
        PatientIdentityProtector identity,
        IPasswordHasher passwordHasher,
        JwtTokenGenerator tokenGenerator,
        LegalRecordService legalRecords,
        LegalComplianceService legalCompliance,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (await db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(request.Email), ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        // The validator guarantees exactly one identity document: a national ID, or a passport with its nationality.
        ProtectedIdentifier? nationalId = null;
        ProtectedIdentifier? passport = null;
        var nationality = PatientIdentityProtector.NormalizeNationality(request.Nationality);
        if (!string.IsNullOrWhiteSpace(request.NationalId))
        {
            var normalized = PatientIdentityProtector.Normalize(request.NationalId);
            var hash = identity.NationalIdHash(normalized);
            if (await db.Patients.IgnoreQueryFilters().AsNoTracking().AnyAsync(p => p.NationalIdHash == hash, ct))
                return Results.Conflict(ErrorResponse.Conflict("This national ID is already registered.", code: "NATIONAL_ID_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));
            nationalId = identity.ProtectNationalId(normalized);
        }
        else
        {
            var normalized = PatientIdentityProtector.Normalize(request.PassportNumber);
            var hash = identity.PassportHash(nationality, normalized);
            if (await db.Patients.IgnoreQueryFilters().AsNoTracking().AnyAsync(p => p.PassportNumberHash == hash, ct))
                return Results.Conflict(ErrorResponse.Conflict("This passport number is already registered for this nationality.", code: "PASSPORT_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));
            passport = identity.ProtectPassport(nationality, normalized);
        }

        // Accepted versions are checked before the account exists, so an outdated version creates nothing.
        var acceptedVersionIds = (request.AcceptedDocumentVersionIds ?? []).Distinct().ToList();
        if (acceptedVersionIds.Count > 0)
            await legalRecords.ResolveAsync(acceptedVersionIds, [LegalAudience.Patient], ct);

        var passwordHash = passwordHasher.Hash(request.Password);
        var user = User.Create(null, request.Email, request.PhoneNumber.Trim(), passwordHash, request.FullName.Trim(), UserRole.Patient);

        var patient = Patient.Create(
            user.Id,
            request.DateOfBirth,
            request.Gender,
            request.BloodType,
            request.WeightKg,
            request.HeightCm,
            request.EmergencyContactName,
            request.EmergencyContactPhone);
        if (nationalId is not null)
            patient.SetNationalId(nationalId);
        if (passport is not null)
            patient.SetPassport(nationality, passport);

        var clinicalSummary = PatientClinicalSummary.Create(patient.Id);
        var (refreshToken, rawRefreshToken) = RefreshToken.Create(user.Id);
        var session = sessions.Start(user, refreshToken.FamilyId, NoBranch);

        db.Users.Add(user);
        db.Patients.Add(patient);
        db.PatientClinicalSummaries.Add(clinicalSummary);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);

        var legalContext = LegalEndpoints.Context(AcceptanceChannel.PatientApp, request.Locale, null, httpContext);
        if (acceptedVersionIds.Count > 0)
            await legalRecords.AcceptAsync(user.Id, Roles.Patient, patient.Id, acceptedVersionIds, legalContext, ct);

        // History sharing needs a consent text in force; without a published text nothing can be consented to yet and
        // the patient grants it later from the app.
        if (request.HistorySharingConsent == true &&
            await CurrentConsentVersionAsync(db, LegalDocumentType.HistorySharingConsent, ct) is { } historyVersionId)
        {
            await legalRecords.GrantByPatientAsync(user.Id, patient.Id, ConsentType.HistorySharing, historyVersionId, legalContext, ct);
        }

        var token = tokenGenerator.GenerateToken(user, patient.Id, session);
        var pending = await legalCompliance.GetPendingAsync(user.Id, Roles.Patient, patient.Id, ct);

        return Results.Ok(new RegisterPatientResponse(
            token,
            user.Id,
            patient.Id,
            user.Role.ToString(),
            rawRefreshToken,
            DateTimeOffset.UtcNow.Add(tokenGenerator.AccessTokenLifetime),
            LegalEndpoints.ToPendingResponse(pending)));
    }

    private static readonly SignInBranch NoBranch = new(null, null, null, BranchSource.None, false);

    private static async Task<Guid?> CurrentConsentVersionAsync(CoreDbContext db, LegalDocumentType documentType, CancellationToken ct)
    {
        var documentId = await db.LegalDocuments.AsNoTracking()
            .Where(d => d.DocumentType == documentType && d.Audience == LegalAudience.Patient)
            .Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(ct);
        if (documentId is null)
            return null;

        var versions = await db.LegalDocumentVersions.AsNoTracking()
            .Where(v => v.LegalDocumentId == documentId && v.Status != LegalVersionStatus.Draft)
            .Select(v => new VersionInfo(v.Id, v.LegalDocumentId, v.VersionNumber, v.Status, v.RequiresReacceptance, v.EffectiveAtUtc, v.PublishedAtUtc, v.TitleAr, v.TitleEn))
            .ToListAsync(ct);
        return LegalVersionRules.InForce(versions, DateTimeOffset.UtcNow)?.Id;
    }

    private static async Task<IResult> RegisterStaff(
        RegisterStaffRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var role = Enum.Parse<UserRole>(request.Role, ignoreCase: true);

        var isTenantAdmin = string.Equals(currentUser.Role, Roles.TenantAdmin, StringComparison.OrdinalIgnoreCase);
        if (isTenantAdmin)
        {
            if (role == UserRole.TenantAdmin)
                return Results.Json(ErrorResponse.Forbidden("Tenant admins can only provision Doctor, Reception, or Nurse accounts.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

            if (!currentUser.TenantId.HasValue || (request.TenantId.HasValue && request.TenantId.Value != currentUser.TenantId.Value))
                return Results.Json(ErrorResponse.Forbidden("You do not have permission to provision staff for another tenant.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        // Staff always belong to an existing tenant; a SuperAdmin caller has none of its own to fall back on.
        Guid tenantId;
        if (isTenantAdmin)
        {
            tenantId = currentUser.TenantId!.Value;
        }
        else
        {
            if (request.TenantId is not { } requestedTenantId || requestedTenantId == Guid.Empty)
                return Results.BadRequest(ErrorResponse.BadRequest("TenantId is required to provision staff.", code: "TENANT_REQUIRED", traceId: httpContext.TraceIdentifier));

            if (!await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == requestedTenantId, ct))
                return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

            tenantId = requestedTenantId;
        }

        if (await db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(request.Email), ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        if (await db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == request.PhoneNumber.Trim(), ct))
            return Results.Conflict(ErrorResponse.Conflict("This phone number is already registered.", code: "PHONE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var passwordHash = passwordHasher.Hash(request.Password);
        var user = User.Create(tenantId, request.Email, request.PhoneNumber.Trim(), passwordHash, request.FullName.Trim(), role);

        db.Users.Add(user);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenantId,
            ModuleNames.Core,
            "User",
            user.Id.ToString(),
            AuditActionType.CreateUser,
            null,
            JsonSerializer.Serialize(new { user.Email, Role = user.Role.ToString(), user.TenantId }),
            "Staff provisioned via register-staff"));

        await db.SaveChangesAsync(ct);

        return Results.Ok(new RegisterStaffResponse(user.Id, user.Email, user.FullName, user.Role.ToString(), user.TenantId));
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        JwtTokenGenerator tokenGenerator,
        LoginAttemptLimiter attemptLimiter,
        LegalComplianceService legalCompliance,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        var identifier = request.EmailOrPhone.Trim();

        // The lock is checked before the password, so a correct guess during lockout is still refused.
        if (await attemptLimiter.GetLockoutRemainingAsync(identifier, ct) is { } remaining)
        {
            httpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(remaining.TotalSeconds)).ToString();
            return Results.Json(
                ErrorResponse.TooManyRequests("Too many failed sign-in attempts for this account. Please try again later.", code: "LOGIN_LOCKED", traceId: traceId),
                statusCode: StatusCodes.Status429TooManyRequests);
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(
            u => u.NormalizedEmail == User.NormalizeEmail(identifier) || u.PhoneNumber == identifier, ct);

        if (user is null || !passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            await attemptLimiter.RecordFailureAsync(identifier, ct);
            return Results.Json(
                ErrorResponse.Unauthorized("Invalid email or password.", code: "INVALID_CREDENTIALS", traceId: traceId),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        await attemptLimiter.ResetAsync(identifier, ct);

        var blocked = await CheckAccountAccessAsync(user, db, traceId, ct);
        if (blocked is not null)
            return blocked;

        // The device key is checked after the password, so it cannot be probed without valid credentials.
        var (branch, branchError) = await sessions.ResolveAsync(user, request.DeviceKey, request.BranchId, traceId, ct);
        if (branchError is not null)
            return branchError;

        var patientId = await GetPatientIdAsync(user, db, ct);
        var (refreshToken, rawRefreshToken) = RefreshToken.Create(user.Id);
        var session = sessions.Start(user, refreshToken.FamilyId, branch!);
        var token = tokenGenerator.GenerateToken(user, patientId, session);

        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);
        await RecordSignInAsync(db, user.Id, ct);
        if (branch!.DeviceId is { } deviceId)
        {
            var now = DateTimeOffset.UtcNow;
            await db.RegisteredDevices.Where(d => d.Id == deviceId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.LastSeenAtUtc, now), ct);
        }

        var pending = await legalCompliance.GetPendingAsync(user.Id, user.Role.ToString(), patientId, ct);

        return Results.Ok(new LoginResponse(
            token,
            user.Id,
            user.Role.ToString(),
            user.TenantId,
            patientId,
            token,
            rawRefreshToken,
            DateTimeOffset.UtcNow.Add(tokenGenerator.AccessTokenLifetime),
            LegalEndpoints.ToPendingResponse(pending),
            branch.BranchId,
            branch.BranchName,
            branch.SelectionRequired,
            session.Id));
    }

    private static async Task<IResult> Refresh(
        RefreshRequest request,
        CoreDbContext db,
        JwtTokenGenerator tokenGenerator,
        IConfiguration configuration,
        LegalComplianceService legalCompliance,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return InvalidRefreshToken(traceId);

        var tokenHash = RefreshToken.HashToken(request.RefreshToken);
        var storedToken = await db.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);

        if (storedToken is null)
            return InvalidRefreshToken(traceId);

        var now = DateTimeOffset.UtcNow;

        // A token that was already rotated is being presented again: either it was stolen or the client is replaying.
        // Revoke the whole family so neither copy can be used. Within a few seconds of the rotation it is treated as a
        // lost race between duplicate client requests instead (still refused, but the family survives).
        var reuseGrace = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue<int?>("Auth:RefreshReuseGraceSeconds") ?? 5, 0, 60));
        if (storedToken.ReplacedByTokenId.HasValue && storedToken.RevokedAtUtc is { } rotatedAt && now - rotatedAt <= reuseGrace)
            return InvalidRefreshToken(traceId);

        if (storedToken.ReplacedByTokenId.HasValue)
        {
            var revoked = await db.RefreshTokens
                .Where(rt => rt.FamilyId == storedToken.FamilyId && rt.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(rt => rt.RevokedAtUtc, now)
                    .SetProperty(rt => rt.UpdatedAt, now), ct);

            db.AuditLogs.Add(AuditLog.Create(
                storedToken.UserId,
                null,
                ModuleNames.Core,
                nameof(RefreshToken),
                storedToken.FamilyId.ToString(),
                AuditActionType.RefreshTokenReuseDetected,
                null,
                JsonSerializer.Serialize(new { ReusedTokenId = storedToken.Id, RevokedTokens = revoked })));
            await db.SaveChangesAsync(ct);
            return InvalidRefreshToken(traceId);
        }

        if (storedToken.RevokedAtUtc.HasValue || storedToken.ExpiresAtUtc <= now || storedToken.IsDeleted)
            return InvalidRefreshToken(traceId);

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == storedToken.UserId, ct);
        if (user is null)
            return InvalidRefreshToken(traceId);

        var blocked = await CheckAccountAccessAsync(user, db, traceId, ct);
        if (blocked is not null)
            return blocked;

        var session = await ResolveRefreshSessionAsync(db, sessions, user, storedToken.FamilyId, now, ct);
        if (session is null)
            return InvalidRefreshToken(traceId);

        var (newRefreshToken, rawNewRefreshToken) = RefreshToken.Create(user.Id, storedToken.FamilyId);

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // Conditional claim: of two concurrent refreshes with the same token exactly one rotates it.
            var claimed = await db.RefreshTokens
                .Where(rt => rt.Id == storedToken.Id && rt.RevokedAtUtc == null && rt.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(rt => rt.RevokedAtUtc, now)
                    .SetProperty(rt => rt.ReplacedByTokenId, newRefreshToken.Id)
                    .SetProperty(rt => rt.UpdatedAt, now), ct);

            if (claimed == 0)
            {
                await tx.RollbackAsync(ct);
                return InvalidRefreshToken(traceId);
            }

            db.RefreshTokens.Add(newRefreshToken);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await RecordSignInAsync(db, user.Id, ct);

        var patientId = await GetPatientIdAsync(user, db, ct);
        var accessToken = tokenGenerator.GenerateToken(user, patientId, session);
        var pending = await legalCompliance.GetPendingAsync(user.Id, user.Role.ToString(), patientId, ct);
        var branchName = await sessions.BranchNameAsync(session.BranchId, ct);
        var selectionRequired = session.BranchId is null && BranchSessionService.IsTenantStaff(user) &&
                                await sessions.HasActiveBranchAsync(user.TenantId!.Value, ct);

        return Results.Ok(new RefreshResponse(
            accessToken,
            accessToken,
            rawNewRefreshToken,
            user.Id,
            user.Role.ToString(),
            user.TenantId,
            patientId,
            DateTimeOffset.UtcNow.Add(tokenGenerator.AccessTokenLifetime),
            LegalEndpoints.ToPendingResponse(pending),
            session.BranchId,
            branchName,
            selectionRequired,
            session.Id));
    }

    // The open session of the refresh token family, kept alive. A family with no session at all (tokens issued before
    // sessions existed) gets one. A session that only expired from idleness resumes with a new session on the same branch
    // and device; every other ended session means the sign-in was ended on purpose, and the refresh is refused.
    // The change is saved together with the rotated token by the caller.
    private static async Task<BranchSession?> ResolveRefreshSessionAsync(
        CoreDbContext db,
        BranchSessionService sessions,
        User user,
        Guid familyId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var open = await db.BranchSessions.FirstOrDefaultAsync(s => s.RefreshTokenFamilyId == familyId && s.SignedOutAtUtc == null, ct);
        if (open is not null)
        {
            open.Touch(now);
            return open;
        }

        var last = await db.BranchSessions.AsNoTracking()
            .Where(s => s.RefreshTokenFamilyId == familyId)
            .OrderByDescending(s => s.SignedInAtUtc)
            .FirstOrDefaultAsync(ct);
        if (last is null)
            return sessions.Start(user, familyId, new SignInBranch(null, null, null, BranchSource.None, false));

        if (last.EndReason != SessionEndReason.Expired)
            return null;

        if (last.DeviceId is { } deviceId &&
            !await db.RegisteredDevices.AsNoTracking().AnyAsync(d => d.Id == deviceId && d.Status == DeviceStatus.Active, ct))
            return null;

        var branchId = last.BranchId;
        if (branchId.HasValue && last.DeviceId is null && user.TenantId.HasValue &&
            await sessions.ActiveBranchAsync(branchId.Value, user.TenantId.Value, ct) is null)
            branchId = null;

        return sessions.Start(user, familyId, new SignInBranch(branchId, null, last.DeviceId, branchId.HasValue ? last.BranchSource : BranchSource.None, false));
    }

    private static async Task<IResult> SelectBranch(
        SelectBranchRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        JwtTokenGenerator tokenGenerator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var traceId = httpContext.TraceIdentifier;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct);
        if (user is null || currentUser.SessionId is not { } sessionId)
            return Results.Json(ErrorResponse.Unauthorized("Your session is no longer valid. Please sign in again.", code: "SESSION_REVOKED", traceId: traceId), statusCode: StatusCodes.Status401Unauthorized);

        if (!BranchSessionService.IsTenantStaff(user))
            return Results.Json(ErrorResponse.Forbidden("Only tenant staff work in a branch.", code: "FORBIDDEN", traceId: traceId), statusCode: StatusCodes.Status403Forbidden);

        var current = await db.BranchSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == user.Id && s.SignedOutAtUtc == null, ct);
        if (current is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session is no longer valid. Please sign in again.", code: "SESSION_REVOKED", traceId: traceId), statusCode: StatusCodes.Status401Unauthorized);

        // A registered device fixes its branch; only the TenantAdmin moves the device.
        if (current.DeviceId.HasValue)
            return Results.Conflict(ErrorResponse.Conflict("This device is registered to a branch; ask the administrator to move the device.", code: "BRANCH_SWITCH_NOT_ALLOWED", traceId: traceId));

        var branch = await sessions.ActiveBranchAsync(request.BranchId, user.TenantId!.Value, ct);
        if (branch is null)
            return Results.NotFound(ErrorResponse.NotFound("The branch could not be found.", code: "BRANCH_NOT_FOUND", traceId: traceId));

        var now = DateTimeOffset.UtcNow;
        var next = current;
        if (current.BranchId != branch.Id)
        {
            // End the old session and start the new one in one commit: the unique open-session index per refresh token
            // family means a concurrent switch cannot leave two open sessions.
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            current.End(SessionEndReason.BranchSwitched, now);
            await db.SaveChangesAsync(ct);
            next = sessions.Start(user, current.RefreshTokenFamilyId, new SignInBranch(branch.Id, branch.Name, null, BranchSource.UserSelected, false));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            await sessions.InvalidateAsync(current.Id, ct);
        }

        var patientId = await GetPatientIdAsync(user, db, ct);
        var accessToken = tokenGenerator.GenerateToken(user, patientId, next);
        return Results.Ok(new SelectBranchResponse(
            accessToken,
            accessToken,
            DateTimeOffset.UtcNow.Add(tokenGenerator.AccessTokenLifetime),
            branch.Id,
            branch.Name,
            next.Id));
    }

    // An atomic single-column update, so a concurrent change of the same user (role, status) is never overwritten.
    private static Task RecordSignInAsync(CoreDbContext db, Guid userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return db.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.LastSignInAtUtc, now), ct);
    }

    // Deactivated users and users of a deactivated tenant cannot sign in or refresh. Subscription status is not
    // checked: an expired or suspended subscription keeps login and read-only access.
    private static async Task<IResult?> CheckAccountAccessAsync(User user, CoreDbContext db, string traceId, CancellationToken ct)
    {
        if (!user.IsActive)
            return Results.Json(
                ErrorResponse.Forbidden("Your account has been deactivated. Please contact support.", code: "ACCOUNT_DEACTIVATED", traceId: traceId),
                statusCode: StatusCodes.Status403Forbidden);

        if (user.TenantId is { } tenantId &&
            !await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId && t.IsActive, ct))
        {
            return Results.Json(
                ErrorResponse.Forbidden("Your organization's account has been deactivated. Please contact support.", code: "TENANT_DEACTIVATED", traceId: traceId),
                statusCode: StatusCodes.Status403Forbidden);
        }

        return null;
    }

    private static async Task<Guid?> GetPatientIdAsync(User user, CoreDbContext db, CancellationToken ct)
    {
        if (user.Role != UserRole.Patient)
            return null;

        return await db.Patients.AsNoTracking()
            .Where(p => p.UserId == user.Id)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
    }

    private static IResult InvalidRefreshToken(string traceId)
        => Results.Json(
            ErrorResponse.Unauthorized("Refresh token is invalid or has expired.", code: "INVALID_REFRESH_TOKEN", traceId: traceId),
            statusCode: StatusCodes.Status401Unauthorized);

    private static async Task<IResult> Logout(
        LogoutRequest? request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(
                ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status401Unauthorized);

        var userId = currentUser.UserId.Value;
        Guid? familyId = null;

        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            var tokenHash = RefreshToken.HashToken(request.RefreshToken);
            var token = await db.RefreshTokens
                .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash && rt.UserId == userId && rt.RevokedAtUtc == null, ct);

            token?.Revoke();
            familyId = token?.FamilyId;
        }
        else
        {
            var activeTokens = await db.RefreshTokens
                .Where(rt => rt.UserId == userId && rt.RevokedAtUtc == null)
                .ToListAsync(ct);

            foreach (var activeToken in activeTokens)
                activeToken.Revoke();
        }

        await db.SaveChangesAsync(ct);

        if (familyId.HasValue)
            await sessions.EndForFamilyAsync(familyId.Value, SessionEndReason.SignOut, ct);
        else if (string.IsNullOrWhiteSpace(request?.RefreshToken))
            await sessions.EndForUserAsync(userId, SessionEndReason.SignOut, revokeTokens: false, ct);

        // The device's push token is removed on sign-out, so the next user of the device never receives these messages.
        if (!string.IsNullOrWhiteSpace(request?.PushToken))
        {
            var now = DateTimeOffset.UtcNow;
            await db.UserPushTokens
                .Where(t => t.Token == request.PushToken && t.UserId == userId && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RevokedAtUtc, now).SetProperty(t => t.UpdatedAt, now), ct);
        }

        return Results.Ok(new LogoutResponse(true, "Logged out successfully."));
    }

    // An Egyptian sends NationalId; a foreign patient sends PassportNumber and Nationality (ISO 3166-1 alpha-2) instead.
    public sealed record RegisterPatientRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        string? NationalId,
        DateOnly DateOfBirth,
        Gender Gender,
        BloodType BloodType,
        decimal WeightKg,
        decimal HeightCm,
        string? EmergencyContactName = null,
        string? EmergencyContactPhone = null,
        List<Guid>? AcceptedDocumentVersionIds = null,
        bool? HistorySharingConsent = null,
        string? Locale = null,
        string? PassportNumber = null,
        string? Nationality = null);

    // PendingLegalDocuments lists the required versions still to accept (and consents still to grant) before new activity.
    public sealed record RegisterPatientResponse(
        string Token,
        Guid UserId,
        Guid PatientId,
        string Role,
        string RefreshToken = "",
        DateTimeOffset? AccessTokenExpiresAtUtc = null,
        LegalEndpoints.LegalPendingResponse? PendingLegalDocuments = null);

    // DeviceKey (a registered device) and BranchId (an unregistered device) are optional: login without either still works,
    // with BranchSelectionRequired set for tenant staff of a tenant that has branches.
    public sealed record LoginRequest(
        string EmailOrPhone,
        string Password,
        string? DeviceKey = null,
        Guid? BranchId = null);

    public sealed record LoginResponse(
        string Token,
        Guid UserId,
        string Role,
        Guid? TenantId,
        Guid? PatientId,
        string AccessToken = "",
        string RefreshToken = "",
        DateTimeOffset? AccessTokenExpiresAtUtc = null,
        LegalEndpoints.LegalPendingResponse? PendingLegalDocuments = null,
        Guid? BranchId = null,
        string? BranchName = null,
        bool BranchSelectionRequired = false,
        Guid? SessionId = null);

    public sealed record RefreshRequest(string RefreshToken);

    public sealed record RefreshResponse(
        string Token,
        string AccessToken,
        string RefreshToken,
        Guid UserId,
        string Role,
        Guid? TenantId,
        Guid? PatientId,
        DateTimeOffset? AccessTokenExpiresAtUtc = null,
        LegalEndpoints.LegalPendingResponse? PendingLegalDocuments = null,
        Guid? BranchId = null,
        string? BranchName = null,
        bool BranchSelectionRequired = false,
        Guid? SessionId = null);

    public sealed record SelectBranchRequest(Guid BranchId);

    public sealed record SelectBranchResponse(
        string Token,
        string AccessToken,
        DateTimeOffset AccessTokenExpiresAtUtc,
        Guid BranchId,
        string BranchName,
        Guid SessionId);

    public sealed record LogoutRequest(string? RefreshToken = null, string? PushToken = null);

    public sealed record LogoutResponse(bool Success, string Message);

    public sealed record RegisterStaffRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        string Role,
        Guid? TenantId = null);

    public sealed record RegisterStaffResponse(
        Guid UserId,
        string Email,
        string FullName,
        string Role,
        Guid? TenantId);
}
