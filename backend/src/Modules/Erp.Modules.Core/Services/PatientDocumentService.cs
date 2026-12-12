using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services;

public sealed class PatientDocumentService : IPatientDocumentService
{
    private readonly CoreDbContext _db;
    private readonly IMediaFileService _media;
    private readonly MediaOptions _options;

    public PatientDocumentService(CoreDbContext db, IMediaFileService media, IOptions<MediaOptions> options)
    {
        _db = db;
        _media = media;
        _options = options.Value;
    }

    public static MediaScope ScopeOf(Guid patientId) => new(MediaScopeTypes.PatientDocuments, patientId);

    public static StoragePartition PartitionOf(Guid patientId) => new(StoragePartitionKind.Patient, patientId);

    public async Task<MediaResult<PatientDocumentInfo>> SaveFromFileAsync(
        Guid patientId,
        Guid userId,
        MediaScope sourceScope,
        Guid sourceFileId,
        string? title,
        Guid? sourceConsultationId,
        Guid? documentId,
        CancellationToken ct)
    {
        var id = documentId ?? Guid.NewGuid();
        if (await _db.PatientDocuments.IgnoreQueryFilters().AnyAsync(d => d.Id == id, ct))
            return MediaResult<PatientDocumentInfo>.Fail(new MediaError("DUPLICATE_RESOURCE", StatusCodes.Status409Conflict, "A document with this id already exists."));

        var copy = await _media.CopyAsync(
            sourceScope,
            sourceFileId,
            new MediaCopyTarget(null, ScopeOf(patientId), PartitionOf(patientId), userId, _options.PatientDocumentsQuotaBytes),
            ct);
        if (!copy.Succeeded)
            return MediaResult<PatientDocumentInfo>.Fail(copy.Error!);

        var file = copy.Value!;
        var document = PatientDocument.Create(
            id,
            patientId,
            file.Id,
            string.IsNullOrWhiteSpace(title) ? file.FileName : title.Trim(),
            sourceConsultationId.HasValue ? PatientDocumentSource.ConsultationChat : PatientDocumentSource.Upload,
            sourceConsultationId,
            userId);
        _db.PatientDocuments.Add(document);
        await _db.SaveChangesAsync(ct);

        return MediaResult<PatientDocumentInfo>.Ok(ToInfo(document, file));
    }

    public async Task<(MediaScope Scope, Guid FileId)?> FindDocumentFileAsync(Guid patientId, Guid documentId, CancellationToken ct)
    {
        var fileId = await _db.PatientDocuments.AsNoTracking()
            .Where(d => d.Id == documentId && d.PatientId == patientId)
            .Select(d => (Guid?)d.StoredFileId)
            .FirstOrDefaultAsync(ct);
        return fileId.HasValue ? (ScopeOf(patientId), fileId.Value) : null;
    }

    public static PatientDocumentInfo ToInfo(PatientDocument document, MediaFileInfo file) => new(
        document.Id,
        document.PatientId,
        document.Title,
        document.Source.ToString(),
        document.SourceConsultationId,
        file,
        document.CreatedAt);
}
