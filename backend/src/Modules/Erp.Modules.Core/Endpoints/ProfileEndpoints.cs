using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// The signed-in user's header data (name, photo, role, tenant and the branch of the current session) and the profile
// photo. The photo follows the direct-upload flow and lives in the user's own storage partition (the tenant's for staff,
// the patient's for patients).
public static class ProfileEndpoints
{
    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/me").RequireAuthorization();

        group.MapGet("/", GetProfile)
            .WithName("GetCurrentUserProfile")
            .WithSummary("Header data of the signed-in user: name, photo link, role, tenant and the branch of the current session.")
            .WithErrorCodes("USER_NOT_FOUND")
            .Produces<CurrentUserProfileResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/photo/uploads", RequestPhotoUpload)
            .WithName("RequestProfilePhotoUpload")
            .WithErrorCodes("PHOTO_NOT_SUPPORTED", "FILE_TOO_LARGE", "INVALID_FILE_TYPE", "STORAGE_QUOTA_EXCEEDED", "UPLOAD_RATE_LIMITED", "STORAGE_UNAVAILABLE")
            .Produces<MediaUploadTicket>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/photo/{fileId:guid}/confirm", ConfirmPhoto)
            .WithName("ConfirmProfilePhoto")
            .WithSummary("Confirms the upload and makes it the profile photo; the photo link appears once the media worker marks it Ready.")
            .WithErrorCodes("FILE_NOT_FOUND", "UPLOAD_NOT_RECEIVED", "UPLOAD_EXPIRED", "FILE_TOO_LARGE", "STORAGE_UNAVAILABLE")
            .Produces<MediaFileInfo>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapDelete("/photo", RemovePhoto)
            .WithName("RemoveProfilePhoto")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }

    private static async Task<IResult> GetProfile(
        ICurrentUserService currentUser,
        CoreDbContext db,
        IBranchDirectory branches,
        IMediaFileService media,
        ITenantModuleAccess moduleAccess,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.FullName, u.Email, u.Role, u.TenantId, u.PreferredLocale, u.PhotoFileId })
            .FirstOrDefaultAsync(ct);
        if (user is null)
            return Results.NotFound(ErrorResponse.NotFound("The user could not be found.", code: "USER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var tenantName = user.TenantId is { } tenantId
            ? await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Name).FirstOrDefaultAsync(ct)
            : null;

        BranchInfo? branch = null;
        if (currentUser.BranchId is { } branchId)
        {
            var found = await branches.GetBranchAsync(branchId, ct);
            if (found is not null && found.TenantId == user.TenantId)
                branch = found;
        }

        string? photoUrl = null;
        DateTimeOffset? photoExpires = null;
        if (user.PhotoFileId is { } photoFileId)
        {
            var links = await media.CreateLinksAsync(TenantBrandingScopes.PhotoOf(userId), photoFileId, ct);
            if (links.Succeeded)
            {
                photoUrl = links.Value!.ThumbnailUrl ?? links.Value.Url;
                photoExpires = links.Value.ExpiresAtUtc;
            }
        }

        var isBranchStaff = user.Role is UserRole.TenantAdmin or UserRole.Reception or UserRole.Doctor or UserRole.Nurse;

        // The caller's tenant modules and their access, so clients show options (for example admitting a patient) only
        // when the module is enabled. Callers without a tenant get an empty list.
        var modules = new List<TenantModuleAccessResponse>();
        if (user.TenantId is { } ownTenantId)
        {
            foreach (var module in ModuleCatalog.Modules.Where(m => m.IsBuilt))
                modules.Add(new TenantModuleAccessResponse(module.Name, (await moduleAccess.GetAccessAsync(ownTenantId, module.Name, ct)).ToString()));
        }

        return Results.Ok(new CurrentUserProfileResponse(
            userId,
            user.FullName,
            User.IsPlaceholderEmail(user.Email) ? null : user.Email,
            user.Role.ToString(),
            user.PreferredLocale,
            currentUser.PatientId,
            user.TenantId,
            tenantName,
            branch?.Id,
            branch?.Name,
            currentUser.SessionId,
            currentUser.DeviceId,
            isBranchStaff && user.TenantId is not null && branch is null,
            user.PhotoFileId,
            photoUrl,
            photoExpires,
            modules));
    }

    private static async Task<IResult> RequestPhotoUpload(
        ImageUploadRequest request,
        ICurrentUserService currentUser,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId || PartitionOf(currentUser) is not { } partition)
            return Results.BadRequest(ErrorResponse.BadRequest("Profile photos are available to tenant staff and patients only.", code: "PHOTO_NOT_SUPPORTED", traceId: httpContext.TraceIdentifier));

        var ticket = await media.RequestUploadAsync(new MediaUploadRequest(
            null, TenantBrandingScopes.PhotoOf(userId), partition, userId, request.FileName, request.ContentType, request.SizeBytes, null, null), ct);
        return ticket.Succeeded
            ? Results.Created($"/api/v1/core/me/photo/{ticket.Value!.FileId}", ticket.Value)
            : ticket.Error!.ToResult(httpContext);
    }

    private static async Task<IResult> ConfirmPhoto(
        Guid fileId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var confirmed = await media.ConfirmUploadAsync(TenantBrandingScopes.PhotoOf(userId), fileId, userId, ct);
        if (!confirmed.Succeeded)
            return confirmed.Error!.ToResult(httpContext);

        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        var previous = user.PhotoFileId;
        user.SetPhoto(fileId);
        db.AuditLogs.Add(AuditLog.Create(
            userId, user.TenantId, ModuleNames.Core, nameof(User), userId.ToString(), AuditActionType.UpdateProfilePhoto,
            JsonSerializer.Serialize(new { PhotoFileId = previous }), JsonSerializer.Serialize(new { PhotoFileId = fileId })));
        await db.SaveChangesAsync(ct);

        return Results.Ok(confirmed.Value);
    }

    private static async Task<IResult> RemovePhoto(ICurrentUserService currentUser, CoreDbContext db, CancellationToken ct)
    {
        if (currentUser.UserId is { } userId && await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) is { PhotoFileId: not null } user)
        {
            var previous = user.PhotoFileId;
            user.SetPhoto(null);
            db.AuditLogs.Add(AuditLog.Create(
                userId, user.TenantId, ModuleNames.Core, nameof(User), userId.ToString(), AuditActionType.UpdateProfilePhoto,
                JsonSerializer.Serialize(new { PhotoFileId = previous }), JsonSerializer.Serialize(new { PhotoFileId = (Guid?)null })));
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    private static StoragePartition? PartitionOf(ICurrentUserService currentUser)
    {
        if (currentUser.Role == Roles.Patient && currentUser.PatientId is { } patientId)
            return new StoragePartition(StoragePartitionKind.Patient, patientId);

        var isTenantStaff = currentUser.Role is Roles.TenantAdmin or Roles.Reception or Roles.Doctor or Roles.Nurse;
        return isTenantStaff && currentUser.TenantId is { } tenantId && tenantId != Guid.Empty
            ? new StoragePartition(StoragePartitionKind.Tenant, tenantId)
            : null;
    }

    public sealed record ImageUploadRequest(string FileName, string ContentType, long SizeBytes);

    public sealed record CurrentUserProfileResponse(
        Guid UserId,
        string FullName,
        string? Email,
        string Role,
        string PreferredLocale,
        Guid? PatientId,
        Guid? TenantId,
        string? TenantName,
        Guid? BranchId,
        string? BranchName,
        Guid? SessionId,
        Guid? DeviceId,
        bool BranchSelectionRequired,
        Guid? PhotoFileId,
        string? PhotoUrl,
        DateTimeOffset? PhotoUrlExpiresAtUtc,
        IReadOnlyList<TenantModuleAccessResponse>? Modules = null);

    // Access is Enabled, ReadOnly (pending, expired after the grace period, suspended or removed) or NotEnabled.
    public sealed record TenantModuleAccessResponse(string Name, string Access);
}
