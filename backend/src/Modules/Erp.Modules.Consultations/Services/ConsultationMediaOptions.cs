namespace Erp.Modules.Consultations.Services;

// The consultation's own attachment quota, read from the shared "Media" section (Core enforces it with the other limits).
public sealed class ConsultationMediaOptions
{
    public long ConsultationQuotaBytes { get; set; } = 200L * 1024 * 1024;
}
