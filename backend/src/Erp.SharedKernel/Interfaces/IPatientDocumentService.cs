using Erp.SharedKernel.Media;

namespace Erp.SharedKernel.Interfaces;

public sealed record PatientDocumentInfo(
    Guid Id,
    Guid PatientId,
    string Title,
    string Source,
    Guid? SourceConsultationId,
    MediaFileInfo File,
    DateTimeOffset CreatedAtUtc);

public sealed record DependentDocumentCopies(PatientDocumentInfo GuardianCopy, PatientDocumentInfo DependentCopy);

// The patient's own documents live in Core. Other modules use this contract to save a chat file to the patient's
// documents and to attach one of the patient's documents to a conversation; the patient id always comes from the token.
public interface IPatientDocumentService
{
    Task<MediaResult<PatientDocumentInfo>> SaveFromFileAsync(
        Guid patientId,
        Guid userId,
        MediaScope sourceScope,
        Guid sourceFileId,
        string? title,
        Guid? sourceConsultationId,
        Guid? documentId,
        CancellationToken ct);

    // A file of a dependent's consultation, saved by the acting guardian: one copy goes to the child's documents (the child
    // keeps it as an adult) and one to the guardian's own documents (kept after the family link ends), all or nothing. The
    // caller has already checked that the guardian is the consultation's acting guardian with an open link.
    Task<MediaResult<DependentDocumentCopies>> SaveFromFileForDependentAsync(
        Guid dependentPatientId,
        Guid guardianPatientId,
        Guid userId,
        MediaScope sourceScope,
        Guid sourceFileId,
        string? title,
        Guid sourceConsultationId,
        Guid? guardianDocumentId,
        Guid? dependentDocumentId,
        CancellationToken ct);

    // The document's file in the patient's documents scope, or null when it does not exist for that patient.
    Task<(MediaScope Scope, Guid FileId)?> FindDocumentFileAsync(Guid patientId, Guid documentId, CancellationToken ct);
}
