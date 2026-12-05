using Erp.SharedKernel.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Erp.Api.Services;

public sealed class LocalFileStorageService : IFileStorageService
{
    private static readonly IReadOnlyDictionary<string, string> MimeToExtension =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = ".jpg",
            ["image/png"] = ".png",
            ["image/webp"] = ".webp",
            ["application/pdf"] = ".pdf"
        };

    private static readonly IReadOnlyDictionary<string, string> ExtensionToMime =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp",
            [".pdf"] = "application/pdf"
        };

    private readonly string _rootPath;

    public LocalFileStorageService(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["FileStorage:RootPath"];
        _rootPath = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "uploads")
            : Path.GetFullPath(configured);
    }

    public async Task<StoredFileResult> SaveAsync(
        Stream content,
        string originalFileName,
        string contentType,
        string subDirectory,
        CancellationToken ct = default)
    {
        if (!MimeToExtension.TryGetValue(contentType, out var extension))
            throw new InvalidOperationException($"Unsupported content type '{contentType}'.");

        var targetDir = ResolveSafeDirectory(subDirectory);
        Directory.CreateDirectory(targetDir);

        var storedFileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(targetDir, storedFileName);

        await using var fileStream = new FileStream(
            fullPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);

        await content.CopyToAsync(fileStream, ct);

        var safeOriginalName = Path.GetFileName(originalFileName);
        return new StoredFileResult(
            storedFileName,
            string.IsNullOrWhiteSpace(safeOriginalName) ? storedFileName : safeOriginalName,
            contentType,
            fileStream.Length);
    }

    public Task<(Stream Stream, string ContentType)?> OpenReadAsync(
        string subDirectory,
        string storedFileName,
        CancellationToken ct = default)
    {
        var safeFileName = Path.GetFileName(storedFileName);
        if (string.IsNullOrWhiteSpace(safeFileName) ||
            !string.Equals(safeFileName, storedFileName, StringComparison.Ordinal))
        {
            return Task.FromResult<(Stream, string)?>(null);
        }

        var targetDir = ResolveSafeDirectory(subDirectory);
        var fullPath = Path.GetFullPath(Path.Combine(targetDir, safeFileName));
        if (!fullPath.StartsWith(targetDir + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !File.Exists(fullPath))
        {
            return Task.FromResult<(Stream, string)?>(null);
        }

        var ext = Path.GetExtension(safeFileName);
        if (!ExtensionToMime.TryGetValue(ext, out var contentType))
            return Task.FromResult<(Stream, string)?>(null);

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        return Task.FromResult<(Stream, string)?>((stream, contentType));
    }

    private string ResolveSafeDirectory(string subDirectory)
    {
        var baseFullPath = Path.GetFullPath(_rootPath);
        var combined = Path.GetFullPath(Path.Combine(baseFullPath, subDirectory));

        if (!combined.StartsWith(baseFullPath + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !string.Equals(combined, baseFullPath, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Invalid storage path.");
        }

        return combined;
    }
}
