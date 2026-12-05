using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Consultations.Entities;

public class PrescriptionItem : BaseEntity
{
    public Guid PrescriptionId { get; private set; }
    public PrescriptionItemType ItemType { get; private set; }
    public Guid? HerbId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Dosage { get; private set; } = string.Empty;
    public string? Frequency { get; private set; }
    public string? Duration { get; private set; }
    public string? Instructions { get; private set; }

    private PrescriptionItem() { }

    public static PrescriptionItem Create(
        Guid prescriptionId,
        PrescriptionItemType itemType,
        Guid? herbId,
        string name,
        string dosage,
        string? frequency,
        string? duration,
        string? instructions)
    {
        return new PrescriptionItem
        {
            PrescriptionId = prescriptionId,
            ItemType = itemType,
            HerbId = itemType == PrescriptionItemType.Herb ? herbId : null,
            Name = name,
            Dosage = dosage,
            Frequency = frequency,
            Duration = duration,
            Instructions = instructions
        };
    }
}
