namespace Erp.SharedKernel.Enums;

// Patient consents recorded by Core. HistorySharing is one platform-wide consent, separate from health-data processing.
public enum ConsentType
{
    HealthDataProcessing,
    HistorySharing,
    Telemedicine
}
