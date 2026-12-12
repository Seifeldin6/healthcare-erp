namespace Erp.Modules.Core.Media.Storage;

public static class FileStorageProviders
{
    public const string Local = "Local";
    public const string S3 = "S3";
}

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    // Empty means Local in Development and S3 everywhere else; Local outside Development stops startup.
    public string? Provider { get; set; }

    public string RootPath { get; set; } = "App_Data/uploads";

    public LocalStorageOptions Local { get; set; } = new();

    public S3StorageOptions S3 { get; set; } = new();
}

public sealed class LocalStorageOptions
{
    // HMAC key for the development signed links; a random per-process key is used when empty.
    public string? SigningKey { get; set; }

    // Base URL put in front of the development links when there is no current request (for example http://localhost:5000).
    public string? PublicBaseUrl { get; set; }
}

public sealed class S3StorageOptions
{
    // Endpoint the API and the media worker use (for example http://seaweedfs:8333 inside the compose network).
    public string? ServiceUrl { get; set; }

    // Endpoint clients reach; pre-signed links are signed for this host. Defaults to ServiceUrl.
    public string? PublicServiceUrl { get; set; }

    public string Region { get; set; } = "us-east-1";
    public string Bucket { get; set; } = "healthcare-erp";
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
    public bool ForcePathStyle { get; set; } = true;
    public bool CreateBucketIfMissing { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 15;
}
