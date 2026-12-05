using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/auth");

        group.MapPost("/register-patient", RegisterPatient)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("RegisterPatient")
            .Produces<RegisterPatientResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/register-pharmacist", RegisterPharmacist)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("RegisterPharmacist")
            .Produces<RegisterPharmacistResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/register-consultant", RegisterConsultant)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("RegisterConsultant")
            .Produces<RegisterConsultantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/register-staff", RegisterStaff)
            .RequireAuthorization("HospitalAdmin")
            .WithName("RegisterStaff")
            .Produces<RegisterStaffResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/login", Login)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("Login")
            .Produces<LoginResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/refresh", Refresh)
            .AllowAnonymous()
            .RequireRateLimiting("auth")
            .WithName("RefreshToken")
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
        IPasswordHasher passwordHasher,
        JwtTokenGenerator tokenGenerator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == request.Email, ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        if (await db.Patients.AsNoTracking().AnyAsync(p => p.NationalId == request.NationalId, ct))
            return Results.Conflict(ErrorResponse.Conflict("This national ID is already registered.", code: "NATIONAL_ID_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var passwordHash = passwordHasher.Hash(request.Password);
        var user = User.Create(null, request.Email, request.PhoneNumber, passwordHash, request.FullName, UserRole.Patient);

        var patient = Patient.Create(
            user.Id,
            request.NationalId,
            request.DateOfBirth,
            request.Gender,
            request.BloodType,
            request.WeightKg,
            request.HeightCm,
            request.EmergencyContactName,
            request.EmergencyContactPhone);

        var clinicalSummary = PatientClinicalSummary.Create(patient.Id);

        db.Users.Add(user);
        db.Patients.Add(patient);
        db.PatientClinicalSummaries.Add(clinicalSummary);
        await db.SaveChangesAsync(ct);

        var token = tokenGenerator.GenerateToken(user, patient.Id);

        return Results.Ok(new RegisterPatientResponse(
            token,
            user.Id,
            patient.Id,
            user.Role.ToString()));
    }

    private static async Task<IResult> RegisterPharmacist(
        RegisterPharmacistRequest request,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        JwtTokenGenerator tokenGenerator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == request.Email, ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var passwordHash = passwordHasher.Hash(request.Password);
        var user = User.Create(request.TenantId, request.Email, request.PhoneNumber, passwordHash, request.FullName, UserRole.Pharmacist);

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        var token = tokenGenerator.GenerateToken(user);

        return Results.Ok(new RegisterPharmacistResponse(
            token,
            user.Id,
            user.Role.ToString(),
            user.TenantId));
    }

    private static async Task<IResult> RegisterConsultant(
        RegisterConsultantRequest request,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        JwtTokenGenerator tokenGenerator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.PhoneNumber) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.FullName))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Email, phone number, password, and full name are required.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));
        }

        var roleInput = !string.IsNullOrWhiteSpace(request.Role)
            ? request.Role.Trim()
            : request.ConsultantType?.Trim() ?? "Pharmacist";

        UserRole userRole;
        if (string.Equals(roleInput, "Pharmacist", StringComparison.OrdinalIgnoreCase))
            userRole = UserRole.Pharmacist;
        else if (string.Equals(roleInput, "Doctor", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(roleInput, "Specialist", StringComparison.OrdinalIgnoreCase))
            userRole = UserRole.Doctor;
        else
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Consultant role must be Pharmacist, Doctor, or Specialist.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));

        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == request.Email, ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var passwordHash = passwordHasher.Hash(request.Password);
        var user = User.Create(request.TenantId, request.Email, request.PhoneNumber, passwordHash, request.FullName, userRole);

        var (refreshToken, rawRefreshToken) = RefreshToken.Create(user.Id);
        db.Users.Add(user);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);

        var token = tokenGenerator.GenerateToken(user);

        return Results.Ok(new RegisterConsultantResponse(
            token,
            token,
            rawRefreshToken,
            user.Id,
            user.Role.ToString(),
            user.TenantId));
    }

    private static async Task<IResult> RegisterStaff(
        RegisterStaffRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.PhoneNumber) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.FullName))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Email, phone number, password, and full name are required.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));
        }

        if (!Enum.TryParse<UserRole>(request.Role, true, out var role) ||
            role is not (UserRole.TenantAdmin or UserRole.Reception or UserRole.Doctor or UserRole.Nurse))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Staff role must be TenantAdmin, Reception, Doctor, or Nurse.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));
        }

        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == request.Email, ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var passwordHash = passwordHasher.Hash(request.Password);
        var tenantId = request.TenantId ?? currentUser.TenantId;
        var user = User.Create(tenantId, request.Email, request.PhoneNumber, passwordHash, request.FullName, role);

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return Results.Ok(new RegisterStaffResponse(user.Id, user.Email, user.FullName, user.Role.ToString(), user.TenantId));
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        JwtTokenGenerator tokenGenerator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(
            u => u.Email == request.EmailOrPhone || u.PhoneNumber == request.EmailOrPhone, ct);

        if (user is null || !passwordHasher.Verify(request.Password, user.PasswordHash))
            return Results.Json(
                ErrorResponse.Unauthorized("Invalid email or password.", code: "INVALID_CREDENTIALS", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status401Unauthorized);

        if (!user.IsActive)
            return Results.Json(
                ErrorResponse.Forbidden("Your account has been deactivated. Please contact support.", code: "ACCOUNT_DEACTIVATED", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);

        Guid? patientId = null;
        if (user.Role == UserRole.Patient)
        {
            var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
            patientId = patient?.Id;
        }

        var token = tokenGenerator.GenerateToken(user, patientId);
        var (refreshToken, rawRefreshToken) = RefreshToken.Create(user.Id);

        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);

        return Results.Ok(new LoginResponse(
            token,
            user.Id,
            user.Role.ToString(),
            user.TenantId,
            patientId,
            token,
            rawRefreshToken));
    }

    private static async Task<IResult> Refresh(
        RefreshRequest request,
        CoreDbContext db,
        JwtTokenGenerator tokenGenerator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Results.Json(
                ErrorResponse.Unauthorized("Refresh token is invalid or has expired.", code: "INVALID_REFRESH_TOKEN", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status401Unauthorized);

        var tokenHash = RefreshToken.HashToken(request.RefreshToken);
        var storedToken = await db.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);

        if (storedToken is null || !storedToken.IsActive)
            return Results.Json(
                ErrorResponse.Unauthorized("Refresh token is invalid or has expired.", code: "INVALID_REFRESH_TOKEN", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status401Unauthorized);

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == storedToken.UserId, ct);
        if (user is null)
            return Results.Json(
                ErrorResponse.Unauthorized("Refresh token is invalid or has expired.", code: "INVALID_REFRESH_TOKEN", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status401Unauthorized);

        if (!user.IsActive)
            return Results.Json(
                ErrorResponse.Forbidden("Your account has been deactivated. Please contact support.", code: "ACCOUNT_DEACTIVATED", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);

        storedToken.Revoke();
        var (newRefreshToken, rawNewRefreshToken) = RefreshToken.Create(user.Id);
        db.RefreshTokens.Add(newRefreshToken);
        await db.SaveChangesAsync(ct);

        Guid? patientId = null;
        if (user.Role == UserRole.Patient)
        {
            var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
            patientId = patient?.Id;
        }

        var accessToken = tokenGenerator.GenerateToken(user, patientId);

        return Results.Ok(new RefreshResponse(
            accessToken,
            accessToken,
            rawNewRefreshToken,
            user.Id,
            user.Role.ToString(),
            user.TenantId,
            patientId));
    }

    private static async Task<IResult> Logout(
        LogoutRequest? request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(
                ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status401Unauthorized);

        var userId = currentUser.UserId.Value;

        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            var tokenHash = RefreshToken.HashToken(request.RefreshToken);
            var token = await db.RefreshTokens
                .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash && rt.UserId == userId && rt.RevokedAtUtc == null, ct);

            token?.Revoke();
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

        return Results.Ok(new LogoutResponse(true, "Logged out successfully."));
    }

    public sealed record RegisterPatientRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        string NationalId,
        DateOnly DateOfBirth,
        Gender Gender,
        BloodType BloodType,
        decimal WeightKg,
        decimal HeightCm,
        string? EmergencyContactName = null,
        string? EmergencyContactPhone = null);

    public sealed record RegisterPatientResponse(
        string Token,
        Guid UserId,
        Guid PatientId,
        string Role);

    public sealed record RegisterPharmacistRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        Guid? TenantId = null);

    public sealed record RegisterPharmacistResponse(
        string Token,
        Guid UserId,
        string Role,
        Guid? TenantId);

    public sealed record RegisterConsultantRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        string? Role = null,
        string? ConsultantType = null,
        Guid? TenantId = null);

    public sealed record RegisterConsultantResponse(
        string Token,
        string AccessToken,
        string RefreshToken,
        Guid UserId,
        string Role,
        Guid? TenantId);

    public sealed record LoginRequest(
        string EmailOrPhone,
        string Password);

    public sealed record LoginResponse(
        string Token,
        Guid UserId,
        string Role,
        Guid? TenantId,
        Guid? PatientId,
        string AccessToken = "",
        string RefreshToken = "");

    public sealed record RefreshRequest(string RefreshToken);

    public sealed record RefreshResponse(
        string Token,
        string AccessToken,
        string RefreshToken,
        Guid UserId,
        string Role,
        Guid? TenantId,
        Guid? PatientId);

    public sealed record LogoutRequest(string? RefreshToken = null);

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
