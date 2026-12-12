using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Media.Storage;

public static class MediaStorageRegistration
{
    public const int MinimumS3SecretLength = 16;

    private static readonly HashSet<string> SampleSecrets = new(StringComparer.OrdinalIgnoreCase)
    {
        "minioadmin", "changeme", "change-me", "secret", "password", "seaweedfs", "admin"
    };

    // Shared by the API and the media worker. The adapter is chosen from the final configuration when first resolved;
    // Validate runs at startup in both hosts.
    public static IServiceCollection AddMediaStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MediaOptions>(configuration.GetSection(MediaOptions.SectionName));
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.SectionName));
        services.AddSingleton<LocalStorageLinkSigner>();
        services.AddSingleton<IFileStorageService>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<FileStorageOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return ResolveProvider(options, environment.IsDevelopment()) == FileStorageProviders.Local
                ? ActivatorUtilities.CreateInstance<LocalFileStorageService>(sp)
                : new S3FileStorageService(options.S3);
        });
        services.AddHostedService<StorageBucketInitializer>();
        return services;
    }

    public static string ResolveProvider(FileStorageOptions options, bool isDevelopment)
    {
        if (string.IsNullOrWhiteSpace(options.Provider))
            return isDevelopment ? FileStorageProviders.Local : FileStorageProviders.S3;

        if (string.Equals(options.Provider, FileStorageProviders.Local, StringComparison.OrdinalIgnoreCase))
            return FileStorageProviders.Local;
        if (string.Equals(options.Provider, FileStorageProviders.S3, StringComparison.OrdinalIgnoreCase))
            return FileStorageProviders.S3;

        throw new InvalidOperationException($"FileStorage:Provider must be '{FileStorageProviders.Local}' or '{FileStorageProviders.S3}'.");
    }

    // Health files never live on an API's local disk outside Development, and the S3 secret must be real.
    public static void Validate(IConfiguration configuration, bool isDevelopment)
    {
        var options = configuration.GetSection(FileStorageOptions.SectionName).Get<FileStorageOptions>() ?? new FileStorageOptions();
        var provider = ResolveProvider(options, isDevelopment);

        if (provider == FileStorageProviders.Local)
        {
            if (!isDevelopment)
                throw new InvalidOperationException("FileStorage:Provider 'Local' is allowed only in Development. Configure S3-compatible storage (FileStorage:S3).");
            return;
        }

        var s3 = options.S3;
        if (!Uri.TryCreate(s3.ServiceUrl, UriKind.Absolute, out _))
            throw new InvalidOperationException("FileStorage:S3:ServiceUrl must be an absolute URL.");
        if (!string.IsNullOrWhiteSpace(s3.PublicServiceUrl) && !Uri.TryCreate(s3.PublicServiceUrl, UriKind.Absolute, out _))
            throw new InvalidOperationException("FileStorage:S3:PublicServiceUrl must be an absolute URL.");
        if (string.IsNullOrWhiteSpace(s3.Bucket))
            throw new InvalidOperationException("FileStorage:S3:Bucket is required.");
        if (string.IsNullOrWhiteSpace(s3.AccessKey) || string.IsNullOrWhiteSpace(s3.SecretKey))
            throw new InvalidOperationException("FileStorage:S3:AccessKey and FileStorage:S3:SecretKey are required.");

        if (!isDevelopment && (s3.SecretKey.Length < MinimumS3SecretLength || SampleSecrets.Contains(s3.SecretKey) || s3.SecretKey.StartsWith('<')))
            throw new InvalidOperationException($"FileStorage:S3:SecretKey must be at least {MinimumS3SecretLength} characters and not a sample value.");
    }
}

// Creates the bucket when it is missing, retrying in the background so a slow or absent storage server never blocks
// startup of the rest of the system.
public sealed class StorageBucketInitializer : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<StorageBucketInitializer> _logger;

    public StorageBucketInitializer(IServiceProvider services, ILogger<StorageBucketInitializer> logger)
    {
        _services = services;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = _services.GetRequiredService<IOptions<FileStorageOptions>>().Value;
        if (!options.S3.CreateBucketIfMissing || _services.GetRequiredService<IFileStorageService>() is not S3FileStorageService storage)
            return;

        var delay = TimeSpan.FromSeconds(2);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await storage.EnsureBucketAsync(stoppingToken);
                return;
            }
            catch (StorageUnavailableException ex)
            {
                _logger.LogWarning(ex, "Object storage bucket check failed; retrying in {Delay}.", delay);
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 300));
        }
    }
}
