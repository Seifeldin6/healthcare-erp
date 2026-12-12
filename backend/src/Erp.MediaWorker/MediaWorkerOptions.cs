namespace Erp.MediaWorker;

public static class MalwareScannerModes
{
    public const string ClamAv = "ClamAV";

    // Development and tests only; startup fails with it in any other environment.
    public const string None = "None";
}

public sealed class MediaWorkerOptions
{
    public const string SectionName = "MediaWorker";

    public int Concurrency { get; set; } = 2;

    // Fair queue: a partition (tenant, consultant or patient) never holds more than this many jobs in processing.
    public int MaxConcurrentPerPartition { get; set; } = 1;

    public int MaxAttempts { get; set; } = 5;
    public int RetryBaseSeconds { get; set; } = 30;
    public int LeaseSeconds { get; set; } = 300;
    public int PollIntervalMilliseconds { get; set; } = 2000;
    public int MaintenanceIntervalSeconds { get; set; } = 60;

    public string MalwareScanner { get; set; } = MalwareScannerModes.ClamAv;
    public string ClamAvHost { get; set; } = "clamav";
    public int ClamAvPort { get; set; } = 3310;
    public int ClamAvTimeoutSeconds { get; set; } = 120;

    public string FfprobePath { get; set; } = "ffprobe";
    public string FfmpegPath { get; set; } = "ffmpeg";
    public string HeifConvertPath { get; set; } = "heif-convert";
    public string PdfToPpmPath { get; set; } = "pdftoppm";
    public int ToolTimeoutSeconds { get; set; } = 120;

    public int ThumbnailMaxPixels { get; set; } = 320;
    public int PreviewMaxPixels { get; set; } = 1280;

    // Decompression-bomb guard: images above this many megapixels are refused before they are decoded.
    public int MaxImageMegapixels { get; set; } = 50;

    public string? TempPath { get; set; }

    // Touched after every poll; the container health check watches its age.
    public string? HeartbeatFile { get; set; }

    public TimeSpan RetryDelay(int attempts)
        => TimeSpan.FromSeconds(Math.Min(RetryBaseSeconds * Math.Pow(2, Math.Max(0, attempts - 1)), 3600));
}
