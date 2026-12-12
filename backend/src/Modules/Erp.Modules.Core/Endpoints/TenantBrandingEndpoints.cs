using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// The tenant's letterhead for printed documents. Every staff role reads it (printing happens at every desk); only the
// TenantAdmin changes it, and every change is audited. The logo is an image in the tenant's storage partition.
public static class TenantBrandingEndpoints
{
    public static IEndpointRouteBuilder MapTenantBrandingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tenant/branding");

        group.MapGet("/", GetBranding)
            .RequireAuthorization(Policies.TenantStaff)
            .WithName("GetTenantBranding")
            .WithSummary("The tenant's letterhead and a short-lived logo link, as printed on receipts, tickets and visit reports.")
            .WithErrorCodes("TENANT_REQUIRED", "TENANT_NOT_FOUND")
            .Produces<TenantLetterhead>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPut("/", UpdateBranding)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("UpdateTenantBranding")
            .WithErrorCodes("TENANT_REQUIRED", "TENANT_NOT_FOUND")
            .Produces<TenantLetterhead>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/logo/uploads", RequestLogoUpload)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("RequestTenantLogoUpload")
            .WithErrorCodes("TENANT_REQUIRED", "FILE_TOO_LARGE", "INVALID_FILE_TYPE", "STORAGE_QUOTA_EXCEEDED", "UPLOAD_RATE_LIMITED", "STORAGE_UNAVAILABLE")
            .Produces<MediaUploadTicket>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/logo/{fileId:guid}/confirm", ConfirmLogo)
            .RequireAuthorization(Policies.TenantAdmin)
            .RequireLegalAcceptance()
            .WithName("ConfirmTenantLogo")
            .WithSummary("Confirms the upload and makes it the tenant's logo; printouts carry the logo link once the media worker marks it Ready.")
            .WithErrorCodes("TENANT_REQUIRED", "FILE_NOT_FOUND", "UPLOAD_NOT_RECEIVED", "UPLOAD_EXPIRED", "FILE_TOO_LARGE", "STORAGE_UNAVAILABLE")
            .Produces<MediaFileInfo>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<IResult> GetBranding(ICurrentUserService currentUser, ITenantBrandingReader reader, HttpContext httpContext, CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId)
            return TenantRequired(httpContext);

        return await reader.GetLetterheadAsync(tenantId, includeLogoLink: true, ct) is { } letterhead
            ? Results.Ok(letterhead)
            : TenantNotFound(httpContext);
    }

    private static async Task<IResult> UpdateBranding(
        UpdateTenantBrandingRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        ITenantBrandingReader reader,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId)
            return TenantRequired(httpContext);
        if (!await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenantId, ct))
            return TenantNotFound(httpContext);

        var branding = await LoadOrCreateAsync(db, tenantId, ct);
        var before = Snapshot(branding);
        branding.Update(request.DisplayName, request.LegalName, request.Address, request.Phone, request.Email,
            request.TaxRegistrationNumber, request.CommercialRegistrationNumber, request.FooterText, DateTimeOffset.UtcNow);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(TenantBranding), tenantId.ToString(), AuditActionType.UpdateTenantBranding,
            before, Snapshot(branding)));
        await db.SaveChangesAsync(ct);

        return Results.Ok(await reader.GetLetterheadAsync(tenantId, includeLogoLink: true, ct));
    }

    private static async Task<IResult> RequestLogoUpload(
        ProfileEndpoints.ImageUploadRequest request,
        ICurrentUserService currentUser,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } userId)
            return TenantRequired(httpContext);

        var ticket = await media.RequestUploadAsync(new MediaUploadRequest(
            null, TenantBrandingScopes.BrandingOf(tenantId), new StoragePartition(StoragePartitionKind.Tenant, tenantId), userId,
            request.FileName, request.ContentType, request.SizeBytes, null, null), ct);
        return ticket.Succeeded
            ? Results.Created($"/api/v1/tenant/branding/logo/{ticket.Value!.FileId}", ticket.Value)
            : ticket.Error!.ToResult(httpContext);
    }

    private static async Task<IResult> ConfirmLogo(
        Guid fileId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOf(currentUser) is not { } tenantId || currentUser.UserId is not { } userId)
            return TenantRequired(httpContext);

        var confirmed = await media.ConfirmUploadAsync(TenantBrandingScopes.BrandingOf(tenantId), fileId, userId, ct);
        if (!confirmed.Succeeded)
            return confirmed.Error!.ToResult(httpContext);

        var branding = await LoadOrCreateAsync(db, tenantId, ct);
        var previous = branding.LogoFileId;
        branding.SetLogo(fileId, DateTimeOffset.UtcNow);
        db.AuditLogs.Add(AuditLog.Create(
            userId, tenantId, ModuleNames.Core, nameof(TenantBranding), tenantId.ToString(), AuditActionType.UpdateTenantLogo,
            JsonSerializer.Serialize(new { LogoFileId = previous }), JsonSerializer.Serialize(new { LogoFileId = fileId })));
        await db.SaveChangesAsync(ct);

        return Results.Ok(confirmed.Value);
    }

    private static async Task<TenantBranding> LoadOrCreateAsync(CoreDbContext db, Guid tenantId, CancellationToken ct)
    {
        var branding = await db.TenantBrandings.FirstOrDefaultAsync(b => b.TenantId == tenantId, ct);
        if (branding is null)
        {
            branding = TenantBranding.Create(tenantId);
            db.TenantBrandings.Add(branding);
        }

        return branding;
    }

    private static string Snapshot(TenantBranding b) => JsonSerializer.Serialize(new
    {
        b.DisplayName, b.LegalName, b.Address, b.Phone, b.Email, b.TaxRegistrationNumber, b.CommercialRegistrationNumber, b.FooterText
    });

    private static Guid? TenantOf(ICurrentUserService currentUser)
        => currentUser.TenantId is { } tenantId && tenantId != Guid.Empty ? tenantId : null;

    private static IResult TenantRequired(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("Tenant context is missing for this account.", code: "TENANT_REQUIRED", traceId: httpContext.TraceIdentifier));

    private static IResult TenantNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    public sealed record UpdateTenantBrandingRequest(
        string? DisplayName,
        string? LegalName,
        string? Address,
        string? Phone,
        string? Email,
        string? TaxRegistrationNumber,
        string? CommercialRegistrationNumber,
        string? FooterText);
}
