using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Erp.MediaWorker.Processing;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Media.Storage;
using Erp.SharedKernel.Media;
using Erp.Tests.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Xunit;

namespace Erp.Tests.Media;

// Media pipeline pieces that need no database, storage server, scanner or external tool.
public class MediaUnitTests
{
    [Theory]
    [InlineData("image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 })]
    [InlineData("image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })]
    [InlineData("application/pdf", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 })]
    [InlineData("audio/ogg", new byte[] { 0x4F, 0x67, 0x67, 0x53 })]
    [InlineData("audio/webm", new byte[] { 0x1A, 0x45, 0xDF, 0xA3 })]
    [InlineData("audio/mpeg", new byte[] { 0x49, 0x44, 0x33, 0x04 })]
    [InlineData("audio/aac", new byte[] { 0xFF, 0xF1, 0x50, 0x80 })]
    public void Signature_MatchesTheDeclaredType(string contentType, byte[] header)
        => Assert.True(FileSignatures.Matches(contentType, header));

    [Fact]
    public void Signature_RecognizesIsoMediaBrands_AndRefusesMismatches()
    {
        Assert.True(FileSignatures.Matches("image/webp", Encoding.ASCII.GetBytes("RIFF\0\0\0\0WEBPVP8 ")));
        Assert.True(FileSignatures.Matches("image/heic", Ftyp("heic", "mif1")));
        Assert.True(FileSignatures.Matches("video/mp4", Ftyp("isom", "iso2")));
        Assert.True(FileSignatures.Matches("video/quicktime", Ftyp("qt  ")));
        Assert.True(FileSignatures.Matches("video/quicktime", [0, 0, 0, 8, (byte)'w', (byte)'i', (byte)'d', (byte)'e']));
        Assert.True(FileSignatures.Matches("audio/mp4", Ftyp("M4A ", "isom")));
        Assert.True(FileSignatures.Matches("video/mp4", Ftyp("XXXX", "mp42")));

        var executable = Encoding.ASCII.GetBytes("MZ\x90\0 this program cannot be run in DOS mode");
        foreach (var type in new[] { "image/jpeg", "image/png", "application/pdf", "video/mp4", "image/heic", "audio/mp4" })
            Assert.False(FileSignatures.Matches(type, executable));

        Assert.False(FileSignatures.Matches("image/jpeg", MediaTestHelper.MinimalPdf()));
        Assert.False(FileSignatures.Matches("application/pdf", MediaTestHelper.Png(4, 4)));
        Assert.False(FileSignatures.Matches("image/heic", Ftyp("isom")));
        Assert.False(FileSignatures.Matches("text/html", Encoding.ASCII.GetBytes("<html>")));
        Assert.False(FileSignatures.Matches("image/png", []));
    }

    [Fact]
    public void Catalog_AcceptsOnlyListedTypes_AndHeicBecomesJpeg()
    {
        Assert.Equal(MediaKind.Image, MediaTypeCatalog.Find("image/JPEG; charset=binary")!.Kind);
        Assert.Equal(MediaKind.VoiceNote, MediaTypeCatalog.Find("audio/x-m4a")!.Kind);
        Assert.Null(MediaTypeCatalog.Find("application/x-msdownload"));
        Assert.Null(MediaTypeCatalog.Find("image/svg+xml"));
        Assert.Null(MediaTypeCatalog.Find(null));

        var heic = MediaTypeCatalog.Find("image/heic")!;
        Assert.Equal("image/jpeg", MediaTypeCatalog.CleanContentType(heic));
        Assert.Equal(".jpg", MediaTypeCatalog.CleanExtension(heic));
        Assert.Equal(".mov", MediaTypeCatalog.CleanExtension(MediaTypeCatalog.Find("video/quicktime")!));
    }

    [Fact]
    public void StorageKeys_KeepEveryPartitionUnderItsOwnPrefix()
    {
        var tenant = Guid.NewGuid();
        var file = Guid.NewGuid();
        Assert.Equal($"quarantine/tenants/{tenant:N}/{file:N}", StorageKeys.Quarantine(StoragePartitionKind.Tenant, tenant, file));
        Assert.Equal($"files/patients/{tenant:N}/{file:N}/original.pdf", StorageKeys.Original(StoragePartitionKind.Patient, tenant, file, ".pdf"));
        Assert.StartsWith($"files/consultants/{tenant:N}/", StorageKeys.Thumbnail(StoragePartitionKind.Consultant, tenant, file));
    }

    [Fact]
    public void LocalLinks_AreBoundToVerbAndExpiry_AndCannotBeTampered()
    {
        var signer = new LocalStorageLinkSigner(Options.Create(new FileStorageOptions()));
        var now = DateTimeOffset.UtcNow;
        var token = signer.Sign(new LocalStorageGrant("PUT", "quarantine/x", "image/png", 100, null, false, now.AddMinutes(5).ToUnixTimeSeconds()));

        Assert.NotNull(signer.Validate(token, "PUT", now));
        Assert.Null(signer.Validate(token, "GET", now));
        Assert.Null(signer.Validate(token, "PUT", now.AddMinutes(6)));

        var parts = token.Split('.');
        var forged = signer.Sign(new LocalStorageGrant("PUT", "files/other", "image/png", 100, null, false, now.AddMinutes(5).ToUnixTimeSeconds())).Split('.')[0];
        Assert.Null(signer.Validate($"{forged}.{parts[1]}", "PUT", now));
        Assert.Null(signer.Validate("not-a-token", "PUT", now));

        var otherSigner = new LocalStorageLinkSigner(Options.Create(new FileStorageOptions()));
        Assert.Null(otherSigner.Validate(token, "PUT", now));
    }

    [Fact]
    public async Task S3Links_AreSignedForThePublicEndpoint_WithTheContentTypeAndDisposition()
    {
        using var storage = new S3FileStorageService(new S3StorageOptions
        {
            ServiceUrl = "http://seaweedfs:8333",
            PublicServiceUrl = "https://files.example.test",
            AccessKey = "erp-access",
            SecretKey = "a-long-random-secret-for-tests",
            Bucket = "health-files"
        });

        var upload = await storage.CreateUploadUrlAsync("quarantine/tenants/a/b", "image/jpeg", 1000, TimeSpan.FromMinutes(15));
        Assert.Equal("PUT", upload.Method);
        Assert.StartsWith("https://files.example.test/health-files/quarantine/tenants/a/b?", upload.Url);
        Assert.Contains("X-Amz-Signature=", upload.Url);
        Assert.Contains("X-Amz-Expires=900", upload.Url);
        Assert.Contains("content-type", Uri.UnescapeDataString(upload.Url));
        Assert.Equal("image/jpeg", upload.Headers["Content-Type"]);
        Assert.InRange(upload.ExpiresAtUtc, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));

        var download = await storage.CreateDownloadUrlAsync("files/tenants/a/b/original.pdf", "application/pdf", "تقرير.pdf", inline: false, TimeSpan.FromMinutes(5));
        var decoded = Uri.UnescapeDataString(download.Url);
        Assert.Contains("response-content-disposition=attachment", decoded);
        Assert.Contains("filename*=UTF-8''", decoded);
        Assert.Contains("response-content-type=application/pdf", decoded);
        Assert.DoesNotContain("seaweedfs", download.Url);
    }

    [Fact]
    public void StorageValidation_RefusesLocalDiskAndWeakSecretsOutsideDevelopment()
    {
        static IConfiguration Config(params (string Key, string Value)[] values)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value))
                .Build();

        MediaStorageRegistration.Validate(Config(), isDevelopment: true);
        Assert.Throws<InvalidOperationException>(() => MediaStorageRegistration.Validate(Config(("FileStorage:Provider", "Local")), isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() => MediaStorageRegistration.Validate(Config(), isDevelopment: false));

        var s3 = new[] { ("FileStorage:S3:ServiceUrl", "http://seaweedfs:8333"), ("FileStorage:S3:AccessKey", "erp") };
        Assert.Throws<InvalidOperationException>(() => MediaStorageRegistration.Validate(Config([.. s3, ("FileStorage:S3:SecretKey", "short")]), isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() => MediaStorageRegistration.Validate(Config([.. s3, ("FileStorage:S3:SecretKey", "<random-secret-at-least-16>")]), isDevelopment: false));
        MediaStorageRegistration.Validate(Config([.. s3, ("FileStorage:S3:SecretKey", "Q2hhbmdlZEFuZFJhbmRvbTEyMzQ1Ng")]), isDevelopment: false);
    }

    [Fact]
    public async Task ClamAv_SpeaksInstream_AndReportsCleanInfectedAndUnavailable()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllBytesAsync(path, Encoding.ASCII.GetBytes("X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*"));
        try
        {
            var (cleanPort, cleanServer) = StartFakeClamd("stream: OK");
            var clean = await new ClamAvScanner("127.0.0.1", cleanPort, TimeSpan.FromSeconds(10)).ScanAsync(path, CancellationToken.None);
            Assert.False(clean.IsInfected);
            var received = await cleanServer;
            Assert.StartsWith("zINSTREAM\0", Encoding.ASCII.GetString(received));
            Assert.Equal(new byte[4], received[^4..]);

            var (infectedPort, infectedServer) = StartFakeClamd("stream: Eicar-Test-Signature FOUND");
            var infected = await new ClamAvScanner("127.0.0.1", infectedPort, TimeSpan.FromSeconds(10)).ScanAsync(path, CancellationToken.None);
            await infectedServer;
            Assert.True(infected.IsInfected);
            Assert.Equal("Eicar-Test-Signature", infected.Signature);

            var closedPort = FreePort();
            await Assert.ThrowsAsync<MalwareScannerUnavailableException>(() =>
                new ClamAvScanner("127.0.0.1", closedPort, TimeSpan.FromSeconds(5)).ScanAsync(path, CancellationToken.None));
            Assert.Throws<MalwareScannerUnavailableException>(() => ClamAvScanner.Parse("INSTREAM size limit exceeded. ERROR"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Images_AreReencodedWithoutMetadata_AndTurnedUpright()
    {
        var directory = Directory.CreateTempSubdirectory("erp-media-unit");
        try
        {
            var input = Path.Combine(directory.FullName, "photo.jpg");
            File.WriteAllBytes(input, MediaTestHelper.JpegWithExif(40, 20, orientation: 6, marker: "GPS 30.0444N 31.2357E Cairo"));
            Assert.True(MediaTestHelper.Contains(File.ReadAllBytes(input), "Cairo"));

            var processor = new SkiaImageProcessor();
            var output = Path.Combine(directory.FullName, "clean.jpg");
            var result = processor.Sanitize(input, output, "image/jpeg", maxMegapixels: 50);

            Assert.NotNull(result);
            Assert.Equal((20, 40), (result.Width, result.Height));
            var clean = File.ReadAllBytes(output);
            Assert.False(MediaTestHelper.Contains(clean, "Exif"));
            Assert.False(MediaTestHelper.Contains(clean, "Cairo"));
            using (var codec = SKCodec.Create(output))
                Assert.Equal(SKEncodedOrigin.TopLeft, codec.EncodedOrigin);

            var thumbnail = Path.Combine(directory.FullName, "thumb.jpg");
            Assert.True(processor.CreateThumbnail(output, thumbnail, 10));
            using (var bitmap = SKBitmap.Decode(thumbnail))
                Assert.True(bitmap.Width <= 10 && bitmap.Height <= 10);

            Assert.Null(processor.Sanitize(input, Path.Combine(directory.FullName, "tiny.jpg"), "image/jpeg", maxMegapixels: 0));

            var garbage = Path.Combine(directory.FullName, "garbage.png");
            File.WriteAllBytes(garbage, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4]);
            Assert.Null(processor.Sanitize(garbage, Path.Combine(directory.FullName, "out.png"), "image/png", 50));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task MissingTools_AreReportedAsMissing_NotAsBadFiles()
    {
        Assert.False(ExternalTool.IsAvailable("erp-tool-that-does-not-exist"));
        await Assert.ThrowsAsync<ToolMissingException>(() =>
            ExternalTool.RunAsync("erp-tool-that-does-not-exist", ["--version"], TimeSpan.FromSeconds(5), CancellationToken.None));
    }

    private static byte[] Ftyp(string major, params string[] compatible)
    {
        var size = 16 + compatible.Length * 4;
        var bytes = new List<byte>();
        var sizeBytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(sizeBytes, size);
        bytes.AddRange(sizeBytes);
        bytes.AddRange(Encoding.ASCII.GetBytes("ftyp" + major));
        bytes.AddRange(new byte[4]);
        foreach (var brand in compatible)
            bytes.AddRange(Encoding.ASCII.GetBytes(brand));
        return bytes.ToArray();
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    // A one-connection clamd stand-in: reads the INSTREAM conversation up to the zero-length terminator, then replies.
    private static (int Port, Task<byte[]> Received) StartFakeClamd(string reply)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var received = Task.Run(async () =>
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                await using var stream = client.GetStream();
                using var buffer = new MemoryStream();

                var command = new byte["zINSTREAM\0".Length];
                await stream.ReadExactlyAsync(command);
                buffer.Write(command);

                var length = new byte[4];
                while (true)
                {
                    await stream.ReadExactlyAsync(length);
                    buffer.Write(length);
                    var size = BinaryPrimitives.ReadInt32BigEndian(length);
                    if (size == 0)
                        break;
                    var chunk = new byte[size];
                    await stream.ReadExactlyAsync(chunk);
                    buffer.Write(chunk);
                }

                await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\0"));
                return buffer.ToArray();
            }
            finally
            {
                listener.Stop();
            }
        });

        return (port, received);
    }
}
