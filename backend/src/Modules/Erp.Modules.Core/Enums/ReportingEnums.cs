namespace Erp.Modules.Core.Enums;

public enum ReportExportStatus
{
    Queued,
    Running,
    Ready,
    Failed,
    Expired
}

public enum ReportFormat
{
    Csv,
    Xlsx,
    Pdf
}

public enum ReportFrequency
{
    Daily,
    Weekly,
    Monthly
}
