namespace Erp.SharedKernel.Interfaces;

// A short-lived signed request the client sends straight to storage; the API never carries the file bytes.
public sealed record PresignedRequest(
    string Url,
    string Method,
    IReadOnlyDictionary<string, string> Headers,
    DateTimeOffset ExpiresAtUtc);

public sealed record StoredObjectInfo(long SizeBytes, string? ContentType);

// Raised by storage adapters when the provider cannot be reached or fails; callers answer STORAGE_UNAVAILABLE and the
// rest of the system keeps working.
public sealed class StorageUnavailableException : Exception
{
    public StorageUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

// Object storage behind one interface: S3-compatible storage (SeaweedFS by default) in every environment, the local
// disk adapter only in Development and tests. Keys are relative paths such as "files/tenants/{id}/{fileId}/original.jpg".
public interface IFileStorageService
{
    // The client must send exactly the returned headers (the content type is part of the signature).
    Task<PresignedRequest> CreateUploadUrlAsync(string objectKey, string contentType, long maxSizeBytes, TimeSpan lifetime, CancellationToken ct = default);

    Task<PresignedRequest> CreateDownloadUrlAsync(string objectKey, string contentType, string downloadFileName, bool inline, TimeSpan lifetime, CancellationToken ct = default);

    Task<StoredObjectInfo?> GetInfoAsync(string objectKey, CancellationToken ct = default);

    Task<Stream?> OpenReadAsync(string objectKey, CancellationToken ct = default);

    Task WriteAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default);

    Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct = default);

    Task DeleteAsync(string objectKey, CancellationToken ct = default);
}
