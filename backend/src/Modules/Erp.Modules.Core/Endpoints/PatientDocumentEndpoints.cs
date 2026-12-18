using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Services;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Endpoints;

// The patient's own documents. Files follow the same direct-upload flow as chat attachments: request a signed link,
// upload to storage, confirm, and wait until the media worker marks the file Ready.
public static class PatientDocumentEndpoints
{
    public sealed record RequestDocumentUploadRequest(
        string FileName,
        string ContentType,
        long SizeBytes,
        string? Title = null,
        int? DurationSeconds = null,
        Guid? DocumentId = null);

    public sealed record DocumentUploadResponse(Guid DocumentId, MediaUploadTicket Upload);

    public sealed record PatientDocumentResponse(
        Guid Id,
        string Title,
        string Source,
        Guid? SourceConsultationId,
        MediaFileInfo File,
        DateTimeOffset CreatedAtUtc,
        MediaFileLinks? Links = null);

    public static IEndpointRouteBuilder MapPatientDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/patients/me/documents").RequireAuthorization(Policies.PatientOnly);

        group.MapPost("/uploads", RequestUpload)
            .RequireLegalAcceptance()
            .WithName("RequestPatientDocumentUpload")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "FILE_TOO_LARGE", "INVALID_FILE_TYPE", "MEDIA_DURATION_TOO_LONG", "STORAGE_QUOTA_EXCEEDED", "UPLOAD_RATE_LIMITED", "STORAGE_UNAVAILABLE")
            .Produces<DocumentUploadResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status429TooManyRequests)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{documentId:guid}/confirm", ConfirmUpload)
            .WithName("ConfirmPatientDocumentUpload")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DOCUMENT_NOT_FOUND", "FILE_NOT_FOUND", "UPLOAD_NOT_RECEIVED", "UPLOAD_EXPIRED", "FILE_TOO_LARGE", "STORAGE_UNAVAILABLE")
            .Produces<PatientDocumentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/", ListDocuments)
            .WithName("ListMyPatientDocuments")
            .WithSummary("The caller's documents, or with dependentPatientId those of a child the caller has an open family link to.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DEPENDENT_NOT_LINKED")
            .Produces<PagedResult<PatientDocumentResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapGet("/{documentId:guid}", GetDocument)
            .WithName("GetMyPatientDocument")
            .WithSummary("One of the caller's documents with a short-lived download link, or with dependentPatientId one of a linked child's documents.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DEPENDENT_NOT_LINKED", "DOCUMENT_NOT_FOUND", "STORAGE_UNAVAILABLE")
            .Produces<PatientDocumentResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status503ServiceUnavailable);

        group.MapDelete("/{documentId:guid}", HideDocument)
            .WithName("HideMyPatientDocument")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DOCUMENT_NOT_FOUND")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    // Owner decision (task 07 follow-up): the patient hides one of their own documents (soft delete). The stored file
    // stays until Media:HiddenDocumentRetentionDays have passed and is then purged by HiddenDocumentPurgeService. Only
    // the patient's document-space copy is affected; a chat file it was saved from stays in the medical record.
    private static async Task<IResult> HideDocument(
        Guid documentId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId || currentUser.UserId is not { } userId)
            return InvalidIdentity(httpContext);

        var document = await db.PatientDocuments.FirstOrDefaultAsync(d => d.Id == documentId && d.PatientId == patientId, ct);
        if (document is null)
            return DocumentNotFound(httpContext);

        var file = await db.StoredFiles.FirstOrDefaultAsync(
            f => f.Id == document.StoredFileId && f.ScopeType == MediaScopeTypes.PatientDocuments && f.ScopeId == patientId, ct);
        if (file is null)
            return DocumentNotFound(httpContext);

        var now = DateTimeOffset.UtcNow;
        document.SoftDelete(userId.ToString());
        file.HideAsPatientDocument(now);
        db.AuditLogs.Add(AuditLog.Create(
            userId,
            null,
            ModuleNames.Core,
            nameof(PatientDocument),
            document.Id.ToString(),
            AuditActionType.HidePatientDocument,
            null,
            System.Text.Json.JsonSerializer.Serialize(new { document.StoredFileId, HiddenAtUtc = now })));
        await db.SaveChangesAsync(ct);

        return Results.NoContent();
    }

    private static async Task<IResult> RequestUpload(
        RequestDocumentUploadRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IMediaFileService media,
        IOptions<MediaOptions> options,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId || currentUser.UserId is not { } userId)
            return InvalidIdentity(httpContext);

        var documentId = request.DocumentId ?? Guid.NewGuid();
        if (await db.PatientDocuments.IgnoreQueryFilters().AnyAsync(d => d.Id == documentId, ct))
            return Results.Conflict(ErrorResponse.Conflict("A document with this id already exists.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var ticket = await media.RequestUploadAsync(new MediaUploadRequest(
            null,
            PatientDocumentService.ScopeOf(patientId),
            PatientDocumentService.PartitionOf(patientId),
            userId,
            request.FileName,
            request.ContentType,
            request.SizeBytes,
            request.DurationSeconds,
            options.Value.PatientDocumentsQuotaBytes), ct);
        if (!ticket.Succeeded)
            return ticket.Error!.ToResult(httpContext);

        var upload = ticket.Value!;
        var title = string.IsNullOrWhiteSpace(request.Title) ? upload.File.FileName : request.Title.Trim();
        db.PatientDocuments.Add(PatientDocument.Create(documentId, patientId, upload.FileId, title, PatientDocumentSource.Upload, null, userId));
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/v1/core/patients/me/documents/{documentId}", new DocumentUploadResponse(documentId, upload));
    }

    private static async Task<IResult> ConfirmUpload(
        Guid documentId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.PatientId is not { } patientId || currentUser.UserId is not { } userId)
            return InvalidIdentity(httpContext);

        var document = await db.PatientDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId && d.PatientId == patientId, ct);
        if (document is null)
            return DocumentNotFound(httpContext);

        var confirmed = await media.ConfirmUploadAsync(PatientDocumentService.ScopeOf(patientId), document.StoredFileId, userId, ct);
        if (!confirmed.Succeeded)
            return confirmed.Error!.ToResult(httpContext);

        return Results.Ok(Map(document, confirmed.Value!));
    }

    private static async Task<IResult> ListDocuments(
        int? pageNumber,
        int? pageSize,
        Guid? dependentPatientId,
        ICurrentUserService currentUser,
        IPatientGuardianshipReader guardians,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, reader) = await ResolveReaderAsync(dependentPatientId, currentUser, guardians, db, httpContext, ct);
        if (error is not null)
            return error;
        var patientId = reader!.PatientId;

        var paging = new PagedRequest { PageNumber = pageNumber ?? 1, PageSize = pageSize ?? 20 };

        var page = await (
                from d in Readable(db, reader)
                join f in db.StoredFiles.AsNoTracking() on d.StoredFileId equals f.Id
                where f.Status != MediaFileStatus.Expired
                orderby d.CreatedAt descending, d.Id descending
                select new { Document = d, File = f })
            .ToPagedResultAsync(paging, ct);

        if (patientId != currentUser.PatientId)
            await AuditDependentReadAsync(db, currentUser, patientId, "PatientDocuments", patientId, page.Items.Count, ct);

        return Results.Ok(PagedResult<PatientDocumentResponse>.Create(
            page.Items.Select(x => Map(x.Document, MediaFileService.ToInfo(x.File))).ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize));
    }

    private static async Task<IResult> GetDocument(
        Guid documentId,
        Guid? dependentPatientId,
        ICurrentUserService currentUser,
        IPatientGuardianshipReader guardians,
        CoreDbContext db,
        IMediaFileService media,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var (error, reader) = await ResolveReaderAsync(dependentPatientId, currentUser, guardians, db, httpContext, ct);
        if (error is not null)
            return error;
        var patientId = reader!.PatientId;

        var document = await Readable(db, reader).FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (document is null)
            return DocumentNotFound(httpContext);

        var scope = PatientDocumentService.ScopeOf(patientId);
        var file = await media.GetAsync(scope, document.StoredFileId, ct);
        if (file is null)
            return DocumentNotFound(httpContext);

        MediaFileLinks? links = null;
        if (file.Status == nameof(MediaFileStatus.Ready))
        {
            var created = await media.CreateLinksAsync(scope, file.Id, ct);
            if (!created.Succeeded)
                return created.Error!.ToResult(httpContext);
            links = created.Value;
        }

        if (patientId != currentUser.PatientId)
            await AuditDependentReadAsync(db, currentUser, patientId, nameof(PatientDocument), document.Id, 1, ct);

        return Results.Ok(Map(document, file, links));
    }

    // Which documents of a library the caller reads. GuardianCopiesOf set: only the copies that guardian user saved from the
    // dependent's consultations.
    private sealed record DocumentReader(Guid PatientId, Guid? GuardianCopiesOf);

    private static IQueryable<PatientDocument> Readable(CoreDbContext db, DocumentReader reader)
    {
        var documents = db.PatientDocuments.AsNoTracking().Where(d => d.PatientId == reader.PatientId);
        return reader.GuardianCopiesOf is { } guardianUserId
            ? documents.Where(d => d.Source == PatientDocumentSource.ConsultationChat && d.SourceConsultationId != null && d.CreatedByUserId == guardianUserId)
            : documents;
    }

    // The signed-in patient, or a dependent the caller has an open family link to (desk-verified or created in the app).
    // A guardian of a dependent under 18 reads the whole library; a guardian of an adult dependent reads only the copies
    // the guardian saved from consultations the guardian requested for the adult, never the adult's own uploads. Reading
    // ends with the link; the guardian's own copies stay in the guardian's library.
    private static async Task<(IResult? Error, DocumentReader? Reader)> ResolveReaderAsync(
        Guid? dependentPatientId, ICurrentUserService currentUser, IPatientGuardianshipReader guardians, CoreDbContext db, HttpContext httpContext, CancellationToken ct)
    {
        if (currentUser.PatientId is not { } self || currentUser.UserId is not { } userId)
            return (InvalidIdentity(httpContext), null);
        if (dependentPatientId is not { } dependent || dependent == self)
            return (null, new DocumentReader(self, null));
        if (!await guardians.IsGuardianOfAsync(self, dependent, ct))
        {
            return (Results.Json(ErrorResponse.Forbidden("You have no open family link to this patient.", code: "DEPENDENT_NOT_LINKED", traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden), null);
        }

        var dateOfBirth = await db.Patients.AsNoTracking().Where(p => p.Id == dependent).Select(p => (DateOnly?)p.DateOfBirth).FirstOrDefaultAsync(ct);
        var minor = dateOfBirth is { } dob && dob.AddYears(PatientRegistryEndpoints.AdultAge) > DateOnly.FromDateTime(DateTime.UtcNow);
        return (null, new DocumentReader(dependent, minor ? null : userId));
    }

    private static async Task AuditDependentReadAsync(
        CoreDbContext db, ICurrentUserService currentUser, Guid dependentPatientId, string entityName, Guid entityId, int count, CancellationToken ct)
    {
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            null,
            ModuleNames.Core,
            entityName,
            entityId.ToString(),
            AuditActionType.ReadDependentRecord,
            null,
            System.Text.Json.JsonSerializer.Serialize(new { DependentPatientId = dependentPatientId, GuardianPatientId = currentUser.PatientId, Documents = count })));
        await db.SaveChangesAsync(ct);
    }

    private static PatientDocumentResponse Map(PatientDocument document, MediaFileInfo file, MediaFileLinks? links = null)
        => new(document.Id, document.Title, document.Source.ToString(), document.SourceConsultationId, file, document.CreatedAt, links);

    private static IResult InvalidIdentity(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("The patient identity could not be determined from your session.", code: "INVALID_PATIENT_IDENTITY", traceId: httpContext.TraceIdentifier));

    private static IResult DocumentNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The document could not be found.", code: "DOCUMENT_NOT_FOUND", traceId: httpContext.TraceIdentifier));
}
