using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Legal;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Erp.Modules.Core.Endpoints;

// Versioned legal documents per audience (Arabic and English), acceptance per user and version, and the SuperAdmin
// publication flow. Reading the published texts is public; nothing here is blocked by a pending acceptance.
public static class LegalEndpoints
{
    public const string PlaceholderNotPublishableCode = "LEGAL_PLACEHOLDER_NOT_PUBLISHABLE";

    public static IEndpointRouteBuilder MapLegalEndpoints(this IEndpointRouteBuilder app)
    {
        var publicGroup = app.MapGroup("/api/legal");

        publicGroup.MapGet("/documents", GetPublishedDocuments)
            .AllowAnonymous()
            .WithName("GetLegalDocuments")
            .WithSummary("Documents with their version in force and any upcoming version, optionally for one audience (website footer, sign-up).")
            .Produces<IReadOnlyList<LegalDocumentResponse>>(StatusCodes.Status200OK);

        publicGroup.MapGet("/documents/{documentId:guid}/versions/{versionNumber:int}", GetPublishedVersion)
            .AllowAnonymous()
            .WithName("GetLegalDocumentVersion")
            .WithSummary("One published or retired version of a document; drafts are never public.")
            .WithErrorCodes(LegalRecordService.DocumentNotFoundCode)
            .Produces<LegalVersionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        publicGroup.MapGet("/me/pending", GetMyPending)
            .RequireAuthorization()
            .WithName("GetMyPendingLegalDocuments")
            .WithSummary("Required versions the caller has not accepted (or, for consent texts, has no active consent for).")
            .Produces<LegalPendingResponse>(StatusCodes.Status200OK);

        publicGroup.MapPost("/acceptances", Accept)
            .RequireAuthorization()
            .WithName("AcceptLegalDocuments")
            .WithSummary("Accepts document versions of the caller's audience. Accepting again returns the existing acceptance; a patient accepting a consent text also grants that consent.")
            .WithErrorCodes(LegalRecordService.DocumentNotFoundCode, LegalRecordService.VersionOutdatedCode)
            .Produces<AcceptLegalDocumentsResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        publicGroup.MapGet("/me/acceptances", GetMyAcceptances)
            .RequireAuthorization()
            .WithName("GetMyLegalAcceptances")
            .Produces<PagedResult<LegalAcceptanceResponse>>(StatusCodes.Status200OK);

        var admin = app.MapGroup("/api/admin/legal").RequireAuthorization(Policies.SuperAdmin);

        admin.MapGet("/documents", GetAllDocumentsForAdmin)
            .WithName("GetLegalDocumentsForAdmin")
            .WithSummary("Every document with all its versions (drafts included), without the texts; optional audience and documentType filters.")
            .Produces<IReadOnlyList<AdminLegalDocumentResponse>>(StatusCodes.Status200OK);

        admin.MapPost("/documents/{documentId:guid}/versions", CreateDraftVersion)
            .WithName("CreateLegalDocumentVersion")
            .WithErrorCodes(LegalRecordService.DocumentNotFoundCode)
            .Produces<LegalVersionResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPut("/versions/{versionId:guid}", UpdateDraftVersion)
            .WithName("UpdateLegalDocumentVersion")
            .WithErrorCodes(LegalRecordService.DocumentNotFoundCode, LegalDocumentVersion.NotDraftCode)
            .Produces<LegalVersionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPost("/versions/{versionId:guid}/publish", PublishVersion)
            .WithName("PublishLegalDocumentVersion")
            .WithSummary("Publishes a draft (immutable from then on) and retires the previous published version; audited with the reason.")
            .WithErrorCodes(LegalRecordService.DocumentNotFoundCode, LegalDocumentVersion.NotDraftCode, PlaceholderNotPublishableCode)
            .Produces<LegalVersionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        app.MapGet("/api/tenant/staff/legal-status", GetStaffLegalStatus)
            .RequireAuthorization(Policies.TenantAdmin)
            .WithName("GetTenantStaffLegalStatus")
            .WithSummary("Acceptance status of the tenant's staff (document types and versions only, never the texts).")
            .WithErrorCodes("TENANT_REQUIRED")
            .Produces<PagedResult<StaffLegalStatusResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<IResult> GetPublishedDocuments(LegalAudience? audience, CoreDbContext db, CancellationToken ct)
    {
        var documents = await db.LegalDocuments.AsNoTracking()
            .Where(d => audience == null || d.Audience == audience)
            .OrderBy(d => d.Audience).ThenBy(d => d.DocumentType)
            .ToListAsync(ct);
        var documentIds = documents.Select(d => d.Id).ToList();
        var versions = await db.LegalDocumentVersions.AsNoTracking()
            .Where(v => documentIds.Contains(v.LegalDocumentId) && v.Status != LegalVersionStatus.Draft)
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var result = new List<LegalDocumentResponse>();
        foreach (var document in documents)
        {
            var own = versions.Where(v => v.LegalDocumentId == document.Id).ToList();
            var infos = own.Select(ToInfo).ToList();
            var current = LegalVersionRules.InForce(infos, now);
            var upcoming = LegalVersionRules.Upcoming(infos, now);
            if (current is null && upcoming is null)
                continue;

            result.Add(new LegalDocumentResponse(
                document.Id,
                document.DocumentType.ToString(),
                document.Audience.ToString(),
                current is null ? null : ToResponse(own.Single(v => v.Id == current.Id)),
                upcoming is null ? null : ToResponse(own.Single(v => v.Id == upcoming.Id))));
        }

        return Results.Ok(result);
    }

    private static async Task<IResult> GetPublishedVersion(Guid documentId, int versionNumber, CoreDbContext db, HttpContext httpContext, CancellationToken ct)
    {
        var version = await db.LegalDocumentVersions.AsNoTracking()
            .FirstOrDefaultAsync(v => v.LegalDocumentId == documentId && v.VersionNumber == versionNumber && v.Status != LegalVersionStatus.Draft, ct);
        return version is null
            ? Results.NotFound(ErrorResponse.NotFound("The legal document version could not be found.", code: "LEGAL_DOCUMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier))
            : Results.Ok(ToResponse(version));
    }

    private static async Task<IResult> GetMyPending(ICurrentUserService currentUser, LegalComplianceService compliance, HttpContext httpContext, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return SessionExpired(httpContext);

        return Results.Ok(ToPendingResponse(await compliance.GetPendingAsync(userId, currentUser.Role, currentUser.PatientId, ct)));
    }

    private static async Task<IResult> Accept(
        AcceptLegalDocumentsRequest request,
        ICurrentUserService currentUser,
        LegalRecordService records,
        LegalComplianceService compliance,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return SessionExpired(httpContext);

        var versionIds = request.DocumentVersionIds.Distinct().ToList();
        IReadOnlyList<LegalAcceptance> acceptances = versionIds.Count == 0
            ? []
            : await records.AcceptAsync(userId, currentUser.Role ?? string.Empty, currentUser.PatientId, versionIds, Context(request.Channel, request.Locale, request.ClientInfo, httpContext), ct);

        var responses = await ToAcceptanceResponsesAsync(db, acceptances.Select(a => a.Id).ToList(), ct);
        var pending = await compliance.GetPendingAsync(userId, currentUser.Role, currentUser.PatientId, ct);
        return Results.Ok(new AcceptLegalDocumentsResponse(responses, ToPendingResponse(pending)));
    }

    private static async Task<IResult> GetMyAcceptances(
        [AsParameters] PagedRequest paged,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return SessionExpired(httpContext);

        var query =
            from a in db.LegalAcceptances.AsNoTracking()
            where a.UserId == userId
            join v in db.LegalDocumentVersions.AsNoTracking() on a.DocumentVersionId equals v.Id
            join d in db.LegalDocuments.AsNoTracking() on v.LegalDocumentId equals d.Id
            orderby a.AcceptedAtUtc descending, a.Id
            select new LegalAcceptanceResponse(a.Id, d.Id, d.DocumentType.ToString(), d.Audience.ToString(), v.Id, v.VersionNumber, a.AcceptedAtUtc, a.Channel.ToString(), a.Locale);

        return Results.Ok(await query.ToPagedResultAsync(paged, ct));
    }

    private static async Task<IResult> GetAllDocumentsForAdmin(LegalAudience? audience, LegalDocumentType? documentType, CoreDbContext db, CancellationToken ct)
    {
        var documents = await db.LegalDocuments.AsNoTracking()
            .Where(d => (audience == null || d.Audience == audience) && (documentType == null || d.DocumentType == documentType))
            .OrderBy(d => d.Audience).ThenBy(d => d.DocumentType)
            .ToListAsync(ct);
        var documentIds = documents.Select(d => d.Id).ToList();
        var versions = await db.LegalDocumentVersions.AsNoTracking()
            .Where(v => documentIds.Contains(v.LegalDocumentId))
            .OrderBy(v => v.VersionNumber)
            .Select(v => new AdminLegalVersionSummary(
                v.Id, v.LegalDocumentId, v.VersionNumber, v.Status.ToString(), v.TitleEn, v.TitleAr, v.IsPlaceholder,
                v.RequiresReacceptance, v.EffectiveAtUtc, v.PublishedAtUtc, v.RetiredAtUtc, v.ContentSha256))
            .ToListAsync(ct);

        return Results.Ok(documents.Select(d => new AdminLegalDocumentResponse(
            d.Id,
            d.DocumentType.ToString(),
            d.Audience.ToString(),
            versions.Where(v => v.DocumentId == d.Id).ToList())).ToList());
    }

    private static async Task<IResult> CreateDraftVersion(
        Guid documentId,
        LegalVersionContentRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!await db.LegalDocuments.AnyAsync(d => d.Id == documentId, ct))
            return Results.NotFound(ErrorResponse.NotFound("The legal document could not be found.", code: "LEGAL_DOCUMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // Two concurrent drafts get the same number; the unique (document, version) index refuses the second one.
        var next = (await db.LegalDocumentVersions.Where(v => v.LegalDocumentId == documentId).MaxAsync(v => (int?)v.VersionNumber, ct) ?? 0) + 1;
        var version = LegalDocumentVersion.CreateDraft(documentId, next, request.TitleAr, request.TitleEn, request.BodyAr, request.BodyEn);
        db.LegalDocumentVersions.Add(version);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, null, ModuleNames.Core, nameof(LegalDocumentVersion), version.Id.ToString(),
            AuditActionType.CreateLegalDocumentVersion, null,
            JsonSerializer.Serialize(new { LegalDocumentId = documentId, version.VersionNumber, version.ContentSha256 })));
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/legal/documents/{documentId}/versions/{version.VersionNumber}", ToResponse(version));
    }

    private static async Task<IResult> UpdateDraftVersion(
        Guid versionId,
        LegalVersionContentRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var version = await db.LegalDocumentVersions.FirstOrDefaultAsync(v => v.Id == versionId, ct);
        if (version is null)
            return Results.NotFound(ErrorResponse.NotFound("The legal document version could not be found.", code: "LEGAL_DOCUMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var previousHash = version.ContentSha256;
        version.UpdateDraft(request.TitleAr, request.TitleEn, request.BodyAr, request.BodyEn);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, null, ModuleNames.Core, nameof(LegalDocumentVersion), version.Id.ToString(),
            AuditActionType.UpdateLegalDocumentVersion,
            JsonSerializer.Serialize(new { ContentSha256 = previousHash }),
            JsonSerializer.Serialize(new { version.ContentSha256 })));
        await db.SaveChangesAsync(ct);

        return Results.Ok(ToResponse(version));
    }

    private static async Task<IResult> PublishVersion(
        Guid versionId,
        PublishLegalVersionRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        LegalComplianceService compliance,
        IHostEnvironment environment,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return SessionExpired(httpContext);

        var version = await db.LegalDocumentVersions.FirstOrDefaultAsync(v => v.Id == versionId, ct);
        if (version is null)
            return Results.NotFound(ErrorResponse.NotFound("The legal document version could not be found.", code: "LEGAL_DOCUMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (version.Status != LegalVersionStatus.Draft)
            return Results.Conflict(ErrorResponse.Conflict("Only a draft version can be published.", code: "LEGAL_VERSION_NOT_DRAFT", traceId: httpContext.TraceIdentifier));

        // The seeded placeholder has no legal effect; outside Development only an edited (lawyer-drafted) text is published.
        if (version.IsPlaceholder && !environment.IsDevelopment())
        {
            return Results.Conflict(ErrorResponse.Conflict(
                "This version still holds the placeholder text. Replace it with the lawyer-drafted text before publishing.",
                code: PlaceholderNotPublishableCode,
                traceId: httpContext.TraceIdentifier));
        }

        var now = DateTimeOffset.UtcNow;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var previous = await db.LegalDocumentVersions
                .Where(v => v.LegalDocumentId == version.LegalDocumentId && v.Status == LegalVersionStatus.Published)
                .ToListAsync(ct);
            foreach (var old in previous)
                old.Retire(now);
            await db.SaveChangesAsync(ct);

            // The users who must accept are told in the app by the background notifier: always for the first version of a
            // document, otherwise only when earlier acceptances no longer count.
            var firstVersion = !await db.LegalDocumentVersions.AnyAsync(
                v => v.LegalDocumentId == version.LegalDocumentId && v.Id != version.Id && v.PublishedAtUtc != null, ct);
            version.Publish(userId, request.Reason.Trim(), request.EffectiveAtUtc, request.RequiresReacceptance, now,
                notifyUsers: firstVersion || request.RequiresReacceptance);
            db.AuditLogs.Add(AuditLog.Create(
                userId, null, ModuleNames.Core, nameof(LegalDocumentVersion), version.Id.ToString(),
                AuditActionType.PublishLegalDocument,
                JsonSerializer.Serialize(new { RetiredVersionIds = previous.Select(v => v.Id).ToList() }),
                JsonSerializer.Serialize(new { version.LegalDocumentId, version.VersionNumber, version.EffectiveAtUtc, version.RequiresReacceptance, version.ContentSha256, version.IsPlaceholder }),
                request.Reason.Trim()));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        await compliance.EvictAllAsync(ct);
        return Results.Ok(ToResponse(version));
    }

    private static async Task<IResult> GetStaffLegalStatus(
        [AsParameters] PagedRequest paged,
        ICurrentUserService currentUser,
        CoreDbContext db,
        LegalComplianceService compliance,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return Results.BadRequest(ErrorResponse.BadRequest("Tenant context is missing for this account.", code: "TENANT_REQUIRED", traceId: httpContext.TraceIdentifier));

        var page = await db.Users.AsNoTracking()
            .Where(u => u.TenantId == tenantId && !u.IsDeleted)
            .OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Select(u => new { u.Id, u.FullName, u.Role, u.IsActive })
            .ToPagedResultAsync(paged, ct);

        var users = page.Items.Select(u => (u.Id, (string?)u.Role.ToString())).ToList();
        var pending = await compliance.GetPendingForUsersAsync(users, ct);
        var userIds = users.Select(u => u.Id).ToList();
        var lastAccepted = await db.LegalAcceptances.AsNoTracking()
            .Where(a => userIds.Contains(a.UserId))
            .GroupBy(a => a.UserId)
            .Select(g => new { UserId = g.Key, Last = g.Max(a => a.AcceptedAtUtc) })
            .ToDictionaryAsync(x => x.UserId, x => (DateTimeOffset?)x.Last, ct);

        var items = page.Items.Select(u => new StaffLegalStatusResponse(
            u.Id,
            u.FullName,
            u.Role.ToString(),
            u.IsActive,
            pending[u.Id].Select(p => new StaffPendingDocument(p.DocumentType, p.Audience, p.VersionNumber, p.EffectiveAtUtc)).ToList(),
            lastAccepted.GetValueOrDefault(u.Id))).ToList();

        return Results.Ok(PagedResult<StaffLegalStatusResponse>.Create(items, page.TotalCount, page.PageNumber, page.PageSize));
    }

    internal static AcceptanceContext Context(AcceptanceChannel channel, string? locale, string? clientInfo, HttpContext httpContext)
        => new(
            channel,
            string.IsNullOrWhiteSpace(locale) ? "ar" : locale.Trim().ToLowerInvariant(),
            string.IsNullOrWhiteSpace(clientInfo) ? httpContext.Request.Headers.UserAgent.ToString() : clientInfo.Trim(),
            httpContext.Connection.RemoteIpAddress?.ToString());

    internal static LegalPendingResponse ToPendingResponse(IReadOnlyList<PendingLegalDocument> pending)
        => new(pending.Select(p => p.DocumentVersionId).ToList(), pending);

    internal static async Task<IReadOnlyList<LegalAcceptanceResponse>> ToAcceptanceResponsesAsync(CoreDbContext db, IReadOnlyList<Guid> acceptanceIds, CancellationToken ct)
    {
        if (acceptanceIds.Count == 0)
            return [];

        return await (
                from a in db.LegalAcceptances.AsNoTracking()
                where acceptanceIds.Contains(a.Id)
                join v in db.LegalDocumentVersions.AsNoTracking() on a.DocumentVersionId equals v.Id
                join d in db.LegalDocuments.AsNoTracking() on v.LegalDocumentId equals d.Id
                select new LegalAcceptanceResponse(a.Id, d.Id, d.DocumentType.ToString(), d.Audience.ToString(), v.Id, v.VersionNumber, a.AcceptedAtUtc, a.Channel.ToString(), a.Locale))
            .ToListAsync(ct);
    }

    private static VersionInfo ToInfo(LegalDocumentVersion v)
        => new(v.Id, v.LegalDocumentId, v.VersionNumber, v.Status, v.RequiresReacceptance, v.EffectiveAtUtc, v.PublishedAtUtc, v.TitleAr, v.TitleEn);

    private static LegalVersionResponse ToResponse(LegalDocumentVersion v) => new(
        v.Id,
        v.LegalDocumentId,
        v.VersionNumber,
        v.Status.ToString(),
        v.TitleAr,
        v.TitleEn,
        v.BodyAr,
        v.BodyEn,
        v.ContentSha256,
        v.IsPlaceholder,
        v.RequiresReacceptance,
        v.EffectiveAtUtc,
        v.PublishedAtUtc);

    private static IResult SessionExpired(HttpContext httpContext)
        => Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

    public sealed record LegalVersionResponse(
        Guid VersionId,
        Guid DocumentId,
        int VersionNumber,
        string Status,
        string TitleAr,
        string TitleEn,
        string BodyAr,
        string BodyEn,
        string ContentSha256,
        bool IsPlaceholder,
        bool RequiresReacceptance,
        DateTimeOffset? EffectiveAtUtc,
        DateTimeOffset? PublishedAtUtc);

    // Current is the version in force; Upcoming is a published version whose effective date is still ahead (notice period).
    public sealed record LegalDocumentResponse(
        Guid DocumentId,
        string DocumentType,
        string Audience,
        LegalVersionResponse? Current,
        LegalVersionResponse? Upcoming);

    public sealed record LegalPendingResponse(IReadOnlyList<Guid> DocumentVersionIds, IReadOnlyList<PendingLegalDocument> Documents);

    public sealed record AcceptLegalDocumentsRequest(
        List<Guid> DocumentVersionIds,
        AcceptanceChannel Channel,
        string? Locale = null,
        string? ClientInfo = null);

    public sealed record LegalAcceptanceResponse(
        Guid Id,
        Guid DocumentId,
        string DocumentType,
        string Audience,
        Guid DocumentVersionId,
        int VersionNumber,
        DateTimeOffset AcceptedAtUtc,
        string Channel,
        string Locale);

    public sealed record AcceptLegalDocumentsResponse(IReadOnlyList<LegalAcceptanceResponse> Acceptances, LegalPendingResponse Pending);

    public sealed record AdminLegalVersionSummary(
        Guid VersionId,
        Guid DocumentId,
        int VersionNumber,
        string Status,
        string TitleEn,
        string TitleAr,
        bool IsPlaceholder,
        bool RequiresReacceptance,
        DateTimeOffset? EffectiveAtUtc,
        DateTimeOffset? PublishedAtUtc,
        DateTimeOffset? RetiredAtUtc,
        string ContentSha256);

    public sealed record AdminLegalDocumentResponse(Guid DocumentId, string DocumentType, string Audience, IReadOnlyList<AdminLegalVersionSummary> Versions);

    public sealed record LegalVersionContentRequest(string TitleAr, string TitleEn, string BodyAr, string BodyEn);

    // EffectiveAtUtc in the future gives a notice period; null or past means effective now. RequiresReacceptance = false
    // is only for editorial fixes: earlier acceptances stay valid.
    public sealed record PublishLegalVersionRequest(string Reason, bool RequiresReacceptance = true, DateTimeOffset? EffectiveAtUtc = null);

    public sealed record StaffPendingDocument(string DocumentType, string Audience, int VersionNumber, DateTimeOffset EffectiveAtUtc);

    public sealed record StaffLegalStatusResponse(
        Guid UserId,
        string FullName,
        string Role,
        bool IsActive,
        IReadOnlyList<StaffPendingDocument> PendingDocuments,
        DateTimeOffset? LastAcceptedAtUtc);
}
