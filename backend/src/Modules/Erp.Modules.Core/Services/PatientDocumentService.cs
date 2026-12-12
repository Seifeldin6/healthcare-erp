using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Constants;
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

    public async Task<MediaResult<DependentDocumentCopies>> SaveFromFileForDependentAsync(
        Guid dependentPatientId,
        Guid guardianPatientId,
        Guid userId,
        MediaScope sourceScope,
        Guid sourceFileId,
        string? title,
        Guid sourceConsultationId,
        Guid? guardianDocumentId,
        Guid? dependentDocumentId,
        CancellationToken ct)
    {
        var guardianId = guardianDocumentId ?? Guid.NewGuid();
        var dependentId = dependentDocumentId ?? Guid.NewGuid();
        if (guardianId == dependentId || await _db.PatientDocuments.IgnoreQueryFilters().AnyAsync(d => d.Id == guardianId || d.Id == dependentId, ct))
            return MediaResult<DependentDocumentCopies>.Fail(new MediaError("DUPLICATE_RESOURCE", StatusCodes.Status409Conflict, "A document with this id already exists."));

        // Each library gets its own stored file in its own partition and quota, so hiding one copy never touches the other.
        // Both copies and both documents commit together, and both libraries' limits are checked before anything is
        // copied to storage.
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var owners = new[] { (PatientId: guardianPatientId, DocumentId: guardianId), (PatientId: dependentPatientId, DocumentId: dependentId) };
        var copied = await _media.CopyManyAsync(
            sourceScope,
            sourceFileId,
            owners.Select(o => new MediaCopyTarget(null, ScopeOf(o.PatientId), PartitionOf(o.PatientId), userId, _options.PatientDocumentsQuotaBytes)).ToList(),
            ct);
        if (!copied.Succeeded)
        {
            await transaction.RollbackAsync(ct);
            _db.ChangeTracker.Clear();
            return MediaResult<DependentDocumentCopies>.Fail(copied.Error!);
        }

        var copies = owners.Select((o, i) => (o.PatientId, o.DocumentId, File: copied.Value![i])).ToList();

        var documents = copies.Select(c => PatientDocument.Create(
                c.DocumentId,
                c.PatientId,
                c.File.Id,
                string.IsNullOrWhiteSpace(title) ? c.File.FileName : title.Trim(),
                PatientDocumentSource.ConsultationChat,
                sourceConsultationId,
                userId))
            .ToList();
        _db.PatientDocuments.AddRange(documents);
        _db.AuditLogs.Add(AuditLog.Create(
            userId,
            null,
            ModuleNames.Core,
            nameof(PatientDocument),
            dependentId.ToString(),
            AuditActionType.SaveDependentConsultationDocument,
            null,
            JsonSerializer.Serialize(new
            {
                DependentPatientId = dependentPatientId,
                GuardianPatientId = guardianPatientId,
                DependentDocumentId = dependentId,
                GuardianDocumentId = guardianId,
                ConsultationId = sourceConsultationId
            })));
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return MediaResult<DependentDocumentCopies>.Ok(new DependentDocumentCopies(
            ToInfo(documents[0], copies[0].File),
            ToInfo(documents[1], copies[1].File)));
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
