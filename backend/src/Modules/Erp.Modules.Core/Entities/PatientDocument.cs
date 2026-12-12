using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

public enum PatientDocumentSource
{
    Upload,
    ConsultationChat
}

// A file in the patient's own document space (uploaded by the patient or saved from a consultation chat).
public class PatientDocument : BaseEntity
{
    public Guid PatientId { get; private set; }
    public Guid StoredFileId { get; private set; }
    public string Title { get; private set; } = default!;
    public PatientDocumentSource Source { get; private set; }
    public Guid? SourceConsultationId { get; private set; }
    public Guid CreatedByUserId { get; private set; }

    private PatientDocument() { }

    public static PatientDocument Create(
        Guid id,
        Guid patientId,
        Guid storedFileId,
        string title,
        PatientDocumentSource source,
        Guid? sourceConsultationId,
        Guid createdByUserId)
    {
        return new PatientDocument
        {
            Id = id,
            PatientId = patientId,
            StoredFileId = storedFileId,
            Title = title,
            Source = source,
            SourceConsultationId = sourceConsultationId,
            CreatedByUserId = createdByUserId
        };
    }
}
