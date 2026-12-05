using Erp.SharedKernel.Entities;

namespace Erp.Modules.TelePharmacy.Entities;

public class Prescription : BaseEntity
{
    private readonly List<PrescriptionItem> _items = [];

    public Guid ConsultationId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid PharmacistProfileId { get; private set; }
    public string PrescriptionNumber { get; private set; } = string.Empty;
    public string? ClinicalDiagnosisSummary { get; private set; }
    public string? InteractionWarnings { get; private set; }
    public string? DietaryAndLifestyleInstructions { get; private set; }
    public int DurationDays { get; private set; }
    public string? PdfDocumentUrl { get; private set; }
    public DateTime IssuedAtUtc { get; private set; } = DateTime.UtcNow;

    public IReadOnlyCollection<PrescriptionItem> Items => _items.AsReadOnly();

    private Prescription() { }

    public static Prescription Create(
        Guid consultationId,
        Guid patientId,
        Guid pharmacistProfileId,
        string prescriptionNumber,
        string? clinicalDiagnosisSummary,
        string? interactionWarnings,
        string? dietaryAndLifestyleInstructions,
        int durationDays,
        string? pdfDocumentUrl)
    {
        return new Prescription
        {
            ConsultationId = consultationId,
            PatientId = patientId,
            PharmacistProfileId = pharmacistProfileId,
            PrescriptionNumber = prescriptionNumber,
            ClinicalDiagnosisSummary = clinicalDiagnosisSummary,
            InteractionWarnings = interactionWarnings,
            DietaryAndLifestyleInstructions = dietaryAndLifestyleInstructions,
            DurationDays = durationDays,
            PdfDocumentUrl = pdfDocumentUrl
        };
    }

    public void AddItem(PrescriptionItem item) => _items.Add(item);

    public void AttachPdf(string pdfUrl) => PdfDocumentUrl = pdfUrl;
}
