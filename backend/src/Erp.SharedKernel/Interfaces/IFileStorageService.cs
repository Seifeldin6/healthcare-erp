namespace Erp.SharedKernel.Interfaces;

public sealed record StoredFileResult(
    string StoredFileName,
    string OriginalFileName,
    string ContentType,
    long SizeBytes);

public interface IFileStorageService
{
    Task<StoredFileResult> SaveAsync(
        Stream content,
        string originalFileName,
        string contentType,
        string subDirectory,
        CancellationToken ct = default);

    Task<(Stream Stream, string ContentType)?> OpenReadAsync(
        string subDirectory,
        string storedFileName,
        CancellationToken ct = default);
}
