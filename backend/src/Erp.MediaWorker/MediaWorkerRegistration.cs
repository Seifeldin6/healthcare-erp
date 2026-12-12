using Erp.MediaWorker.Processing;
using Erp.MediaWorker.Queue;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Media.Storage;
using Microsoft.Extensions.Options;

namespace Erp.MediaWorker;

public static class MediaWorkerRegistration
{
    public static IServiceCollection AddMediaProcessing(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MediaWorkerOptions>(configuration.GetSection(MediaWorkerOptions.SectionName));

        services.AddSingleton<IMalwareScanner>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MediaWorkerOptions>>().Value;
            return string.Equals(options.MalwareScanner, MalwareScannerModes.None, StringComparison.OrdinalIgnoreCase)
                ? new DisabledMalwareScanner()
                : new ClamAvScanner(options.ClamAvHost, options.ClamAvPort, TimeSpan.FromSeconds(options.ClamAvTimeoutSeconds));
        });
        services.AddSingleton<IMediaTools>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MediaWorkerOptions>>().Value;
            return new FfmpegMediaTools(options.FfprobePath, options.FfmpegPath, TimeSpan.FromSeconds(options.ToolTimeoutSeconds));
        });
        services.AddSingleton<IHeicConverter>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MediaWorkerOptions>>().Value;
            return new HeifConvertConverter(options.HeifConvertPath, TimeSpan.FromSeconds(options.ToolTimeoutSeconds));
        });
        services.AddSingleton<IPdfPreviewer>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MediaWorkerOptions>>().Value;
            return new PdftoppmPreviewer(options.PdfToPpmPath, TimeSpan.FromSeconds(options.ToolTimeoutSeconds));
        });
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();

        services.AddScoped<MediaJobQueue>();
        services.AddScoped<MediaProcessor>();
        services.AddScoped<MediaMaintenance>();
        return services;
    }

    // Outside Development the worker must scan with ClamAV, store on S3-compatible storage, and have its tools installed.
    public static void Validate(IConfiguration configuration, bool isDevelopment)
    {
        MediaStorageRegistration.Validate(configuration, isDevelopment);
        if (isDevelopment)
            return;

        var options = configuration.GetSection(MediaWorkerOptions.SectionName).Get<MediaWorkerOptions>() ?? new MediaWorkerOptions();
        if (!string.Equals(options.MalwareScanner, MalwareScannerModes.ClamAv, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("MediaWorker:MalwareScanner must be 'ClamAV' outside Development.");

        var limits = configuration.GetSection(MediaOptions.SectionName).Get<MediaOptions>() ?? new MediaOptions();
        var required = new List<string> { options.FfprobePath, options.FfmpegPath, options.PdfToPpmPath };
        if (limits.HeicEnabled)
            required.Add(options.HeifConvertPath);

        var missing = required.Where(tool => !ExternalTool.IsAvailable(tool)).ToList();
        if (missing.Count > 0)
            throw new InvalidOperationException($"Media tools are missing: {string.Join(", ", missing)}.");
    }
}
