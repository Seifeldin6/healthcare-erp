using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class VisitPrescriptionItem : BaseEntity
{
    public Guid VisitPrescriptionId { get; private set; }
    public string MedicationName { get; private set; } = string.Empty;
    public string Dosage { get; private set; } = string.Empty;
    public string? Frequency { get; private set; }
    public string? Duration { get; private set; }
    public string? Instructions { get; private set; }

    private VisitPrescriptionItem() { }

    public static VisitPrescriptionItem Create(
        Guid visitPrescriptionId,
        string medicationName,
        string dosage,
        string? frequency,
        string? duration,
        string? instructions,
        Guid? id = null)
    {
        return new VisitPrescriptionItem
        {
            Id = id ?? Guid.NewGuid(),
            VisitPrescriptionId = visitPrescriptionId,
            MedicationName = medicationName,
            Dosage = dosage,
            Frequency = frequency,
            Duration = duration,
            Instructions = instructions
        };
    }

    public void Update(
        string medicationName,
        string dosage,
        string? frequency,
        string? duration,
        string? instructions)
    {
        MedicationName = medicationName;
        Dosage = dosage;
        Frequency = frequency;
        Duration = duration;
        Instructions = instructions;
    }
}
