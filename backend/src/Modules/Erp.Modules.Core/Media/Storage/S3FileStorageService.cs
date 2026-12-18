using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
using Erp.SharedKernel.Interfaces;

namespace Erp.Modules.Core.Media.Storage;

// S3-compatible object storage (SeaweedFS by default, or any S3 API). Two clients share the credentials: one for the
// server's own calls on the internal endpoint, one that only signs links for the endpoint clients can reach (signing is
// local computation, the host is part of the signature).
public sealed class S3FileStorageService : IFileStorageService, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly AmazonS3Client _signer;
    private readonly string _bucket;
    private readonly Protocol _publicProtocol;

    public S3FileStorageService(S3StorageOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ServiceUrl))
            throw new InvalidOperationException("FileStorage:S3:ServiceUrl is required.");

        var credentials = new BasicAWSCredentials(options.AccessKey ?? string.Empty, options.SecretKey ?? string.Empty);
        var publicUrl = string.IsNullOrWhiteSpace(options.PublicServiceUrl) ? options.ServiceUrl : options.PublicServiceUrl;

        _client = new AmazonS3Client(credentials, BuildConfig(options.ServiceUrl, options));
        _signer = new AmazonS3Client(credentials, BuildConfig(publicUrl, options));
        _bucket = options.Bucket;
        _publicProtocol = publicUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? Protocol.HTTP : Protocol.HTTPS;
    }

    public Task<PresignedRequest> CreateUploadUrlAsync(string objectKey, string contentType, long maxSizeBytes, TimeSpan lifetime, CancellationToken ct = default)
    {
        var expires = DateTimeOffset.UtcNow.Add(lifetime);
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = objectKey,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = expires.UtcDateTime,
            Protocol = _publicProtocol
        };
        // The declared size is a signed header: the storage refuses a PUT whose body has any other length, so a link can
        // never push a larger object into the bucket than the size the quota check accepted.
        request.Headers.ContentLength = maxSizeBytes;
        var url = _signer.GetPreSignedURL(request);

        return Task.FromResult(new PresignedRequest(url, "PUT", new Dictionary<string, string> { ["Content-Type"] = contentType }, expires));
    }

    public Task<PresignedRequest> CreateDownloadUrlAsync(string objectKey, string contentType, string downloadFileName, bool inline, TimeSpan lifetime, CancellationToken ct = default)
    {
        var expires = DateTimeOffset.UtcNow.Add(lifetime);
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = objectKey,
            Verb = HttpVerb.GET,
            Expires = expires.UtcDateTime,
            Protocol = _publicProtocol
        };
        request.ResponseHeaderOverrides.ContentType = contentType;
        request.ResponseHeaderOverrides.ContentDisposition = ContentDispositionHeader.Build(downloadFileName, inline);

        return Task.FromResult(new PresignedRequest(_signer.GetPreSignedURL(request), "GET", new Dictionary<string, string>(), expires));
    }

    public async Task<StoredObjectInfo?> GetInfoAsync(string objectKey, CancellationToken ct = default)
    {
        try
        {
            var metadata = await _client.GetObjectMetadataAsync(new GetObjectMetadataRequest { BucketName = _bucket, Key = objectKey }, ct);
            return new StoredObjectInfo(metadata.ContentLength, metadata.Headers.ContentType);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            throw new StorageUnavailableException("Object storage did not answer the metadata request.", ex);
        }
    }

    public async Task<Stream?> OpenReadAsync(string objectKey, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.GetObjectAsync(new GetObjectRequest { BucketName = _bucket, Key = objectKey }, ct);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            throw new StorageUnavailableException("Object storage did not answer the read request.", ex);
        }
    }

    public async Task WriteAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default)
    {
        try
        {
            await _client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _bucket,
                Key = objectKey,
                InputStream = content,
                ContentType = contentType,
                AutoCloseStream = false,
                UseChunkEncoding = false
            }, ct);
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            throw new StorageUnavailableException("Object storage did not accept the write.", ex);
        }
    }

    public async Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct = default)
    {
        try
        {
            await _client.CopyObjectAsync(new CopyObjectRequest
            {
                SourceBucket = _bucket,
                SourceKey = sourceKey,
                DestinationBucket = _bucket,
                DestinationKey = destinationKey
            }, ct);
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            throw new StorageUnavailableException("Object storage did not complete the copy.", ex);
        }
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        try
        {
            await _client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = _bucket, Key = objectKey }, ct);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            throw new StorageUnavailableException("Object storage did not complete the delete.", ex);
        }
    }

    public async Task EnsureBucketAsync(CancellationToken ct)
    {
        try
        {
            if (!await AmazonS3Util.DoesS3BucketExistV2Async(_client, _bucket))
                await _client.PutBucketAsync(new PutBucketRequest { BucketName = _bucket }, ct);
        }
        catch (Exception ex) when (IsUnavailable(ex, ct))
        {
            throw new StorageUnavailableException("Object storage did not answer the bucket check.", ex);
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _signer.Dispose();
    }

    private static AmazonS3Config BuildConfig(string serviceUrl, S3StorageOptions options) => new()
    {
        ServiceURL = serviceUrl,
        ForcePathStyle = options.ForcePathStyle,
        AuthenticationRegion = options.Region,
        Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 1, 300)),
        MaxErrorRetry = 2,
        // Self-hosted S3 servers do not all support the SDK's default trailing checksums.
        RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
    };

    private static bool IsUnavailable(Exception ex, CancellationToken ct)
        => ex is AmazonServiceException or AmazonClientException or HttpRequestException or IOException
           || (ex is OperationCanceledException && !ct.IsCancellationRequested);
}
