using Erp.SharedKernel.Media;

namespace Erp.Modules.Core.Media;

// Upload limits shared by the API (checked before a link is issued) and the media worker (checked on the real bytes).
public sealed class MediaOptions
{
    public const string SectionName = "Media";

    public long ImageMaxBytes { get; set; } = 10L * 1024 * 1024;
    public long VideoMaxBytes { get; set; } = 25L * 1024 * 1024;
    public long PdfMaxBytes { get; set; } = 15L * 1024 * 1024;
    public long VoiceNoteMaxBytes { get; set; } = 5L * 1024 * 1024;
    public int VideoMaxSeconds { get; set; } = 60;
    public int VoiceNoteMaxSeconds { get; set; } = 120;
    public bool VoiceNotesEnabled { get; set; } = true;
    // Owner decision (task 07 follow-up): HEIC is refused and the apps convert photos to JPEG before upload.
    public bool HeicEnabled { get; set; }

    public long ConsultationQuotaBytes { get; set; } = 200L * 1024 * 1024;
    public long PatientDocumentsQuotaBytes { get; set; } = 500L * 1024 * 1024;
    public long PartitionQuotaBytes { get; set; } = 50L * 1024 * 1024 * 1024;

    public int UploadRequestsPerMinutePerPartition { get; set; } = 60;
    public int UploadRequestsPerMinutePerUser { get; set; } = 20;

    public int UploadLinkMinutes { get; set; } = 15;
    public int DownloadLinkMinutes { get; set; } = 5;
    public int ConfirmWindowMinutes { get; set; } = 60;

    // Days a hidden patient document's file is kept before it is purged. The period is set after legal review; until
    // then it is unset and hidden files are kept indefinitely (startup logs a warning).
    public int? HiddenDocumentRetentionDays { get; set; }
    public int HiddenDocumentPurgeIntervalMinutes { get; set; } = 60;

    public long MaxBytes(MediaKind kind) => kind switch
    {
        MediaKind.Image => ImageMaxBytes,
        MediaKind.Video => VideoMaxBytes,
        MediaKind.Pdf => PdfMaxBytes,
        MediaKind.VoiceNote => VoiceNoteMaxBytes,
        _ => 0
    };

    public int? MaxSeconds(MediaKind kind) => kind switch
    {
        MediaKind.Video => VideoMaxSeconds,
        MediaKind.VoiceNote => VoiceNoteMaxSeconds,
        _ => null
    };
}
