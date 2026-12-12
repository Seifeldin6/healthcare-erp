using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Erp.MediaWorker;
using Erp.MediaWorker.Processing;
using Erp.MediaWorker.Queue;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Media;
using Erp.Modules.Core.Media.Storage;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using Xunit;

namespace Erp.Tests.Media;

[Collection("IntegrationTests")]
public class MediaPipelineTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public MediaPipelineTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DirectUpload_Confirm_Worker_ThenSignedLinksOnlyForParticipants()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var stranger = await s.RegisterPatientAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var pdf = MediaTestHelper.MinimalPdf();

        var ticket = await MediaTestHelper.RequestUploadOkAsync(c.Patient.Client, c.ConsultationId, "lab-report.pdf", "application/pdf", pdf.Length);
        Assert.Equal($"/api/v1/consultations/{c.ConsultationId}/attachments/{ticket.Upload.FileId}", ticket.AttachmentUrl);
        Assert.Equal("PendingUpload", ticket.Upload.File.Status);
        Assert.Contains("/api/v1/files/local/", ticket.Upload.UploadUrl);

        // Pending files are not listed, cannot be linked, and cannot be sent yet
        var pending = await c.Patient.Client.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(ticket.AttachmentUrl, TestAuthHelper.JsonOptions);
        Assert.Null(pending!.Links);
        await ScenarioHelper.AssertErrorAsync(await SendAsync(c.Patient.Client, c.ConsultationId, null, ticket.Upload.FileId), HttpStatusCode.BadRequest, "INVALID_ATTACHMENT");

        await ScenarioHelper.AssertErrorAsync(await Confirm(c.Patient.Client, c.ConsultationId, ticket.Upload.FileId), HttpStatusCode.Conflict, "UPLOAD_NOT_RECEIVED");

        // The signed link takes only the signed content type
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.PutAsync(_factory.CreateClient(), ticket.Upload, pdf, "image/png"), HttpStatusCode.Forbidden, "STORAGE_LINK_INVALID");
        Assert.Equal(HttpStatusCode.OK, (await MediaTestHelper.PutAsync(_factory.CreateClient(), ticket.Upload, pdf)).StatusCode);

        // Only the uploader confirms; another participant or a stranger cannot
        await ScenarioHelper.AssertErrorAsync(await Confirm(c.Consultant, c.ConsultationId, ticket.Upload.FileId), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await Confirm(stranger.Client, c.ConsultationId, ticket.Upload.FileId), HttpStatusCode.Forbidden, "FORBIDDEN");

        var confirmed = await Confirm(c.Patient.Client, c.ConsultationId, ticket.Upload.FileId);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal("Queued", (await confirmed.Content.ReadFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(TestAuthHelper.JsonOptions))!.File.Status);
        Assert.Equal(HttpStatusCode.OK, (await Confirm(c.Patient.Client, c.ConsultationId, ticket.Upload.FileId)).StatusCode);

        // A queued file can be sent: text chat keeps working while the worker is busy, the attachment shows its state
        var sent = await SendAsync(c.Patient.Client, c.ConsultationId, "My lab report", ticket.Upload.FileId);
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        var message = (await sent.Content.ReadFromJsonAsync<ConsultationEndpoints.ChatMessageResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("File", message.MessageType);
        Assert.Equal("Queued", message.Attachment!.Status);
        await ScenarioHelper.AssertErrorAsync(await SendAsync(c.Patient.Client, c.ConsultationId, "again", ticket.Upload.FileId), HttpStatusCode.BadRequest, "INVALID_ATTACHMENT");

        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, ticket.Upload.FileId));

        var ready = await c.Consultant.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(ticket.AttachmentUrl, TestAuthHelper.JsonOptions);
        Assert.Equal("Ready", ready!.File.Status);
        Assert.NotNull(ready.Links);
        var download = await _factory.CreateClient().GetAsync(ready.Links.Url);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);

        // Range requests work on the signed link (video and audio streaming)
        var range = new HttpRequestMessage(HttpMethod.Get, ready.Links.Url);
        range.Headers.Range = new RangeHeaderValue(0, 3);
        var partial = await _factory.CreateClient().SendAsync(range);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal("%PDF"u8.ToArray(), await partial.Content.ReadAsByteArrayAsync());

        // A tampered link is refused
        await ScenarioHelper.AssertErrorAsync(await _factory.CreateClient().GetAsync(ready.Links.Url + "x"), HttpStatusCode.Forbidden, "STORAGE_LINK_INVALID");

        var list = await c.Patient.Client.GetFromJsonAsync<Erp.SharedKernel.Pagination.PagedResult<ConsultationEndpoints.AttachmentResponse>>(
            $"/api/v1/consultations/{c.ConsultationId}/attachments", TestAuthHelper.JsonOptions);
        Assert.Single(list!.Items);
        Assert.NotNull(list.Items[0].Links);

        // Strangers, admins and other consultations never see the file
        await ScenarioHelper.AssertErrorAsync(await stranger.Client.GetAsync(ticket.AttachmentUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await superAdmin.GetAsync(ticket.AttachmentUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        var other = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        await ScenarioHelper.AssertErrorAsync(await other.Patient.Client.GetAsync($"/api/v1/consultations/{other.ConsultationId}/attachments/{ticket.Upload.FileId}"), HttpStatusCode.NotFound, "FILE_NOT_FOUND");
    }

    [Fact]
    public async Task UploadRequests_CheckTypeExtensionSizeDurationParticipantAndOpenChat()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var stranger = await s.RegisterPatientAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");

        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "run.exe", "application/x-msdownload", 100), HttpStatusCode.BadRequest, "INVALID_FILE_TYPE");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "photo.exe", "image/jpeg", 100), HttpStatusCode.BadRequest, "INVALID_FILE_TYPE");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "page.svg", "image/svg+xml", 100), HttpStatusCode.BadRequest, "INVALID_FILE_TYPE");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "big.jpg", "image/jpeg", 10L * 1024 * 1024 + 1), HttpStatusCode.BadRequest, "FILE_TOO_LARGE");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "clip.mp4", "video/mp4", 26L * 1024 * 1024), HttpStatusCode.BadRequest, "FILE_TOO_LARGE");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "scan.pdf", "application/pdf", 16L * 1024 * 1024), HttpStatusCode.BadRequest, "FILE_TOO_LARGE");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "clip.mov", "video/quicktime", 1000, durationSeconds: 61), HttpStatusCode.BadRequest, "MEDIA_DURATION_TOO_LONG");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "note.m4a", "audio/mp4", 1000, durationSeconds: 121), HttpStatusCode.BadRequest, "MEDIA_DURATION_TOO_LONG");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "empty.pdf", "application/pdf", 0), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        foreach (var (name, type) in new[] { ("clip.mov", "video/quicktime"), ("note.ogg", "audio/ogg"), ("x-ray.webp", "image/webp") })
            Assert.Equal(HttpStatusCode.Created, (await MediaTestHelper.RequestUploadAsync(c.Consultant, c.ConsultationId, name, type, 1000)).StatusCode);

        // Owner decision: HEIC is refused by default (Media:HeicEnabled=false); the apps convert photos to JPEG first.
        foreach (var (name, type) in new[] { ("photo.HEIC", "image/heic"), ("photo.heif", "image/heif") })
            await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Consultant, c.ConsultationId, name, type, 1000), HttpStatusCode.BadRequest, "INVALID_FILE_TYPE");

        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(stranger.Client, c.ConsultationId, "a.pdf", "application/pdf", 10), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(superAdmin, c.ConsultationId, "a.pdf", "application/pdf", 10), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, Guid.NewGuid(), "a.pdf", "application/pdf", 10), HttpStatusCode.NotFound, "CONSULTATION_NOT_FOUND");

        // Client-generated ids are honored once
        var fileId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "a.pdf", "application/pdf", 10, fileId: fileId)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "a.pdf", "application/pdf", 10, fileId: fileId), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");

        var cancel = await c.Patient.Client.PostAsJsonAsync($"/api/consultations/{c.ConsultationId}/cancel", new ConsultationEndpoints.CancelConsultationRequest("Feeling better"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "late.pdf", "application/pdf", 10), HttpStatusCode.Conflict, "CHAT_CLOSED");
        await ScenarioHelper.AssertErrorAsync(await Confirm(c.Patient.Client, c.ConsultationId, fileId), HttpStatusCode.Conflict, "CHAT_CLOSED");
    }

    [Fact]
    public async Task QuotaAndUploadRate_ArePerConsultationAndPerUser()
    {
        await using var limited = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Media:ConsultationQuotaBytes"] = "1000",
                ["Media:UploadRequestsPerMinutePerUser"] = "3",
                ["Media:UploadRequestsPerMinutePerPartition"] = "100000"
            })));
        var s = new ScenarioHelper(limited);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, limited);

        Assert.Equal(HttpStatusCode.Created, (await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "a.pdf", "application/pdf", 600)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "b.pdf", "application/pdf", 600), HttpStatusCode.Conflict, "ATTACHMENT_QUOTA_EXCEEDED");
        Assert.Equal(HttpStatusCode.Created, (await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "c.pdf", "application/pdf", 300)).StatusCode);

        // A rejected file no longer counts against the quota
        using (var scope = limited.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await db.StoredFiles.Where(f => f.ScopeId == c.ConsultationId && f.DeclaredSizeBytes == 600)
                .ExecuteUpdateAsync(set => set.SetProperty(f => f.Status, MediaFileStatus.Rejected));
        }

        Assert.Equal(HttpStatusCode.Created, (await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "d.pdf", "application/pdf", 100)).StatusCode);
        var limitedResponse = await MediaTestHelper.RequestUploadAsync(c.Patient.Client, c.ConsultationId, "e.pdf", "application/pdf", 10);
        await ScenarioHelper.AssertErrorAsync(limitedResponse, HttpStatusCode.TooManyRequests, "UPLOAD_RATE_LIMITED");
        Assert.True(limitedResponse.Headers.RetryAfter is not null);

        // Another patient has a window of their own
        var other = await MediaTestHelper.CreatePaidConsultationAsync(s, limited);
        Assert.Equal(HttpStatusCode.Created, (await MediaTestHelper.RequestUploadAsync(other.Patient.Client, other.ConsultationId, "x.pdf", "application/pdf", 10)).StatusCode);
    }

    [Fact]
    public async Task UnconfirmedUploads_Expire_AndOversizedUploadsAreRejectedAtConfirm()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);

        var stale = await MediaTestHelper.RequestUploadOkAsync(c.Patient.Client, c.ConsultationId, "stale.pdf", "application/pdf", 50);
        await BackdateAsync(stale.Upload.FileId, TimeSpan.FromHours(2));
        await ScenarioHelper.AssertErrorAsync(await Confirm(c.Patient.Client, c.ConsultationId, stale.Upload.FileId), HttpStatusCode.Conflict, "UPLOAD_EXPIRED");

        var swept = await MediaTestHelper.RequestUploadOkAsync(c.Patient.Client, c.ConsultationId, "swept.pdf", "application/pdf", 50);
        await BackdateAsync(swept.Upload.FileId, TimeSpan.FromHours(2));
        using (var scope = _factory.Services.CreateScope())
        {
            var maintenance = new MediaMaintenance(
                scope.ServiceProvider.GetRequiredService<CoreDbContext>(),
                scope.ServiceProvider.GetRequiredService<IFileStorageService>(),
                scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MediaOptions>>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<MediaMaintenance>.Instance);
            Assert.True(await maintenance.ExpireUnconfirmedUploadsAsync(CancellationToken.None) >= 1);
        }

        Assert.Equal(MediaFileStatus.Expired, await StatusAsync(swept.Upload.FileId));

        // The declared size reserved the quota; sending more is refused at confirm and the object is removed
        var declaredSmall = await MediaTestHelper.RequestUploadOkAsync(c.Patient.Client, c.ConsultationId, "report.pdf", "application/pdf", 10);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var storage = scope.ServiceProvider.GetRequiredService<IFileStorageService>();
            var key = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().StoredFiles.Where(f => f.Id == declaredSmall.Upload.FileId).Select(f => f.QuarantineKey).SingleAsync();
            await storage.WriteAsync(key, new MemoryStream(MediaTestHelper.MinimalPdf()), "application/pdf");
            await ScenarioHelper.AssertErrorAsync(await Confirm(c.Patient.Client, c.ConsultationId, declaredSmall.Upload.FileId), HttpStatusCode.BadRequest, "FILE_TOO_LARGE");
            Assert.Null(await storage.GetInfoAsync(key));
        }

        Assert.Equal(MediaFileStatus.Rejected, await StatusAsync(declaredSmall.Upload.FileId));

        // The development upload link itself refuses a body larger than signed
        var ticket = await MediaTestHelper.RequestUploadOkAsync(c.Patient.Client, c.ConsultationId, "small.pdf", "application/pdf", 4);
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.PutAsync(_factory.CreateClient(), ticket.Upload, MediaTestHelper.MinimalPdf()), HttpStatusCode.BadRequest, "FILE_TOO_LARGE");
    }

    [Fact]
    public async Task Worker_RejectsFakeTypesAndMalware_AndRetriesWhenTheScannerIsDown()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);

        // A PDF renamed to .png passes the declared checks but not the real signature
        var disguised = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "scan.png", "image/png", MediaTestHelper.MinimalPdf());
        Assert.Equal(MediaFileStatus.Rejected, await MediaTestHelper.ProcessAsync(_factory.Services, disguised.File.Id));
        var rejected = await c.Patient.Client.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(disguised.AttachmentUrl, TestAuthHelper.JsonOptions);
        Assert.Equal(MediaRejectionCodes.InvalidFileType, rejected!.File.RejectionCode);
        Assert.Null(rejected.Links);
        await ScenarioHelper.AssertErrorAsync(await SendAsync(c.Patient.Client, c.ConsultationId, null, disguised.File.Id), HttpStatusCode.BadRequest, "INVALID_ATTACHMENT");

        var scanner = new FakeMalwareScanner { Verdict = _ => new ScanResult(true, "Eicar-Test-Signature") };
        var infected = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "report.pdf", "application/pdf", MediaTestHelper.MinimalPdf());
        Assert.Equal(MediaFileStatus.Rejected, await MediaTestHelper.ProcessAsync(_factory.Services, infected.File.Id, scanner));
        Assert.Equal(1, scanner.Calls);
        using (var scope = _factory.Services.CreateScope())
        {
            var file = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().StoredFiles.AsNoTracking().SingleAsync(f => f.Id == infected.File.Id);
            Assert.Equal(MediaRejectionCodes.MalwareDetected, file.RejectionCode);
            Assert.Null(file.ObjectKey);
            Assert.Null(await scope.ServiceProvider.GetRequiredService<IFileStorageService>().GetInfoAsync(file.QuarantineKey));
        }

        // Scanner unavailable: back to the queue with a delay, then Failed after the last attempt
        var unavailable = new FakeMalwareScanner { Verdict = _ => throw new MalwareScannerUnavailableException("ClamAV did not answer.") };
        var retried = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "later.pdf", "application/pdf", MediaTestHelper.MinimalPdf());
        var options = new MediaWorkerOptions { MalwareScanner = MalwareScannerModes.None, MaxAttempts = 2, RetryBaseSeconds = 30 };
        Assert.Equal(MediaFileStatus.Queued, await MediaTestHelper.ProcessAsync(_factory.Services, retried.File.Id, unavailable, workerOptions: options));
        Assert.Null(await MediaTestHelper.ProcessAsync(_factory.Services, retried.File.Id, unavailable, workerOptions: options));

        await MakeDueAsync(retried.File.Id);
        Assert.Equal(MediaFileStatus.Failed, await MediaTestHelper.ProcessAsync(_factory.Services, retried.File.Id, unavailable, workerOptions: options));
    }

    [Fact]
    public async Task Images_LoseExifAndGetThumbnails_BeforeAnyoneCanDownloadThem()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var photo = MediaTestHelper.JpegWithExif(60, 30, orientation: 6, marker: "GPS 30.0444N 31.2357E home address");

        var uploaded = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "rash.jpg", "image/jpeg", photo);
        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, uploaded.File.Id));

        var ready = (await c.Consultant.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(uploaded.AttachmentUrl, TestAuthHelper.JsonOptions))!;
        Assert.Equal((30, 60), (ready.File.Width, ready.File.Height));
        Assert.True(ready.File.HasThumbnail);

        var bytes = await _factory.CreateClient().GetByteArrayAsync(ready.Links!.Url);
        Assert.False(MediaTestHelper.Contains(bytes, "Exif"));
        Assert.False(MediaTestHelper.Contains(bytes, "home address"));

        var thumbnail = await _factory.CreateClient().GetByteArrayAsync(ready.Links.ThumbnailUrl!);
        using var decoded = SKBitmap.Decode(thumbnail);
        Assert.True(decoded.Width <= 320 && decoded.Height <= 320);
    }

    [Fact]
    public async Task FairQueue_ServesEachPartitionsOldestJobFirst_AndRespectsThePerPartitionLimit()
    {
        var busyTenant = new StoragePartition(StoragePartitionKind.Tenant, Guid.NewGuid());
        var smallClinic = new StoragePartition(StoragePartitionKind.Tenant, Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        var busy1 = await QueueFileAsync(busyTenant, now.AddMinutes(-10));
        var busy2 = await QueueFileAsync(busyTenant, now.AddMinutes(-9));
        var busy3 = await QueueFileAsync(busyTenant, now.AddMinutes(-8));
        var small1 = await QueueFileAsync(smallClinic, now.AddMinutes(-1));
        var ids = new[] { busy1, busy2, busy3, small1 };

        using var scope = _factory.Services.CreateScope();
        var queue = new MediaJobQueue(scope.ServiceProvider.GetRequiredService<CoreDbContext>());
        var lease = TimeSpan.FromMinutes(5);

        Assert.Equal(busy1, await queue.ClaimNextAsync(2, lease, ids, CancellationToken.None));
        Assert.Equal(small1, await queue.ClaimNextAsync(2, lease, ids, CancellationToken.None));
        Assert.Equal(busy2, await queue.ClaimNextAsync(2, lease, ids, CancellationToken.None));
        Assert.Null(await queue.ClaimNextAsync(2, lease, ids, CancellationToken.None));

        // With one job per partition in flight, the busy tenant waits until its running job finishes
        Assert.Null(await queue.ClaimNextAsync(1, lease, ids, CancellationToken.None));

        // A crashed worker's job is claimed again once its lease expired
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        await db.StoredFiles.Where(f => f.Id == busy1)
            .ExecuteUpdateAsync(set => set.SetProperty(f => f.LeaseUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.Equal(busy1, await queue.ClaimNextAsync(2, lease, ids, CancellationToken.None));
        var reclaimed = await db.StoredFiles.AsNoTracking().SingleAsync(f => f.Id == busy1);
        Assert.Equal(2, reclaimed.Attempts);
    }

    [RequiresToolsFact("ffmpeg", "ffprobe")]
    public async Task Videos_AreRemuxedWithoutLocation_DurationChecked_AndGetAPosterFrame()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var directory = Directory.CreateTempSubdirectory("erp-media-video");
        try
        {
            var video = Path.Combine(directory.FullName, "clip.mp4");
            var made = await ExternalTool.RunAsync("ffmpeg",
                ["-v", "error", "-y", "-f", "lavfi", "-i", "testsrc=duration=2:size=64x48:rate=10", "-f", "lavfi", "-i", "sine=duration=2",
                 "-metadata", "location=+30.0444+031.2357/", "-metadata", "title=Private clinic visit", "-c:v", "mpeg4", "-c:a", "aac", "-shortest", video],
                TimeSpan.FromSeconds(60), CancellationToken.None);
            Assert.Equal(0, made.ExitCode);
            var bytes = await File.ReadAllBytesAsync(video);
            Assert.True(MediaTestHelper.Contains(bytes, "Private clinic visit"));

            var uploaded = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "clip.mp4", "video/mp4", bytes);
            Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, uploaded.File.Id));

            var ready = (await c.Patient.Client.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(uploaded.AttachmentUrl, TestAuthHelper.JsonOptions))!;
            Assert.Equal(2, ready.File.DurationSeconds);
            Assert.True(ready.File.HasThumbnail);
            var clean = await _factory.CreateClient().GetByteArrayAsync(ready.Links!.Url);
            Assert.False(MediaTestHelper.Contains(clean, "Private clinic visit"));
            Assert.False(MediaTestHelper.Contains(clean, "+30.0444"));

            var sent = await SendAsync(c.Patient.Client, c.ConsultationId, null, uploaded.File.Id);
            Assert.Equal("Video", (await sent.Content.ReadFromJsonAsync<ConsultationEndpoints.ChatMessageResponse>(TestAuthHelper.JsonOptions))!.MessageType);

            var tooLong = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "long.mp4", "video/mp4", bytes);
            var shortLimit = new MediaOptions { VideoMaxSeconds = 1 };
            Assert.Equal(MediaFileStatus.Rejected, await MediaTestHelper.ProcessAsync(_factory.Services, tooLong.File.Id, limits: shortLimit));
            Assert.Equal(MediaRejectionCodes.DurationTooLong, (await c.Patient.Client.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(tooLong.AttachmentUrl, TestAuthHelper.JsonOptions))!.File.RejectionCode);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [RequiresToolsFact("ffmpeg", "ffprobe")]
    public async Task VoiceNotes_AreCheckedAsAudio_AndLimitedInDuration()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var directory = Directory.CreateTempSubdirectory("erp-media-voice");
        try
        {
            var note = Path.Combine(directory.FullName, "note.m4a");
            var made = await ExternalTool.RunAsync("ffmpeg",
                ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=3", "-metadata", "artist=Patient Name", "-c:a", "aac", "-f", "mp4", note],
                TimeSpan.FromSeconds(60), CancellationToken.None);
            Assert.Equal(0, made.ExitCode);
            var bytes = await File.ReadAllBytesAsync(note);

            var uploaded = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "note.m4a", "audio/mp4", bytes);
            Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, uploaded.File.Id));
            var ready = (await c.Patient.Client.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(uploaded.AttachmentUrl, TestAuthHelper.JsonOptions))!;
            Assert.Equal(3, ready.File.DurationSeconds);
            Assert.False(MediaTestHelper.Contains(await _factory.CreateClient().GetByteArrayAsync(ready.Links!.Url), "Patient Name"));

            var sent = await SendAsync(c.Patient.Client, c.ConsultationId, null, uploaded.File.Id);
            Assert.Equal("VoiceNote", (await sent.Content.ReadFromJsonAsync<ConsultationEndpoints.ChatMessageResponse>(TestAuthHelper.JsonOptions))!.MessageType);

            var tooLong = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "long.m4a", "audio/mp4", bytes);
            Assert.Equal(MediaFileStatus.Rejected, await MediaTestHelper.ProcessAsync(_factory.Services, tooLong.File.Id, limits: new MediaOptions { VoiceNoteMaxSeconds = 2 }));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [RequiresToolsFact("pdftoppm")]
    public async Task Pdfs_GetAFirstPagePreview()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var uploaded = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Consultant, c.ConsultationId, "radiology.pdf", "application/pdf", MediaTestHelper.MinimalPdf());
        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, uploaded.File.Id));

        var ready = (await c.Consultant.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(uploaded.AttachmentUrl, TestAuthHelper.JsonOptions))!;
        Assert.True(ready.File.HasPreview);
        Assert.True(ready.File.HasThumbnail);
        var preview = await _factory.CreateClient().GetByteArrayAsync(ready.Links!.PreviewUrl!);
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, preview[..3]);
    }

    [RequiresToolsFact("heif-convert", "heif-enc")]
    public async Task HeicPhotos_AreConvertedToJpeg_WhenHeicIsSwitchedOn()
    {
        // HEIC is refused by default; this host switches it on, as an operator can with Media:HeicEnabled=true.
        var heicFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Media:HeicEnabled"] = "true" })));
        var s = new ScenarioHelper(heicFactory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, heicFactory);
        var directory = Directory.CreateTempSubdirectory("erp-media-heic");
        try
        {
            var png = Path.Combine(directory.FullName, "source.png");
            await File.WriteAllBytesAsync(png, MediaTestHelper.Png(32, 16));
            var heic = Path.Combine(directory.FullName, "photo.heic");
            Assert.Equal(0, (await ExternalTool.RunAsync("heif-enc", ["-o", heic, png], TimeSpan.FromSeconds(60), CancellationToken.None)).ExitCode);

            var uploaded = await MediaTestHelper.UploadAndConfirmAsync(heicFactory, c.Patient.Client, c.ConsultationId, "photo.heic", "image/heic", await File.ReadAllBytesAsync(heic));
            Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(heicFactory.Services, uploaded.File.Id));
            var ready = (await c.Patient.Client.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(uploaded.AttachmentUrl, TestAuthHelper.JsonOptions))!;
            Assert.Equal("image/jpeg", ready.File.ContentType);
            Assert.Equal("photo.jpg", ready.File.FileName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [RequiresServiceFact("ERP_TEST_CLAMAV_HOST", "ClamAV (clamd)")]
    public async Task ClamAv_DetectsTheEicarTestFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*");
            var port = int.TryParse(Environment.GetEnvironmentVariable("ERP_TEST_CLAMAV_PORT"), out var p) ? p : 3310;
            var scanner = new ClamAvScanner(Environment.GetEnvironmentVariable("ERP_TEST_CLAMAV_HOST")!, port, TimeSpan.FromSeconds(60));
            var result = await scanner.ScanAsync(path, CancellationToken.None);
            Assert.True(result.IsInfected);

            await File.WriteAllTextAsync(path, "A harmless lab report.");
            Assert.False((await scanner.ScanAsync(path, CancellationToken.None)).IsInfected);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [RequiresServiceFact("ERP_TEST_S3_SERVICE_URL", "S3-compatible storage (SeaweedFS)")]
    public async Task S3Storage_WritesReadsCopiesAndSignsWorkingLinks()
    {
        using var storage = new S3FileStorageService(new S3StorageOptions
        {
            ServiceUrl = Environment.GetEnvironmentVariable("ERP_TEST_S3_SERVICE_URL"),
            AccessKey = Environment.GetEnvironmentVariable("ERP_TEST_S3_ACCESS_KEY"),
            SecretKey = Environment.GetEnvironmentVariable("ERP_TEST_S3_SECRET_KEY"),
            Bucket = Environment.GetEnvironmentVariable("ERP_TEST_S3_BUCKET") ?? "healthcare-erp-tests"
        });
        await storage.EnsureBucketAsync(CancellationToken.None);

        var key = $"quarantine/tests/{Guid.NewGuid():N}";
        var pdf = MediaTestHelper.MinimalPdf();
        using var http = new HttpClient();

        var upload = await storage.CreateUploadUrlAsync(key, "application/pdf", pdf.Length, TimeSpan.FromMinutes(5));
        var put = new HttpRequestMessage(HttpMethod.Put, upload.Url) { Content = new ByteArrayContent(pdf) };
        put.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        Assert.True((await http.SendAsync(put)).IsSuccessStatusCode);

        Assert.Equal(pdf.Length, (await storage.GetInfoAsync(key))!.SizeBytes);
        var copy = key + "-copy";
        await storage.CopyAsync(key, copy);
        var download = await storage.CreateDownloadUrlAsync(copy, "application/pdf", "report.pdf", false, TimeSpan.FromMinutes(5));
        Assert.Equal(pdf, await http.GetByteArrayAsync(download.Url));

        await storage.DeleteAsync(key);
        await storage.DeleteAsync(copy);
        Assert.Null(await storage.GetInfoAsync(key));
    }

    private static Task<HttpResponseMessage> Confirm(HttpClient client, Guid consultationId, Guid fileId)
        => client.PostAsync($"/api/v1/consultations/{consultationId}/attachments/{fileId}/confirm", null);

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, Guid consultationId, string? content, Guid? fileId)
        => client.PostAsJsonAsync($"/api/v1/consultations/{consultationId}/messages", new ConsultationEndpoints.SendChatMessageRequest(content, fileId), TestAuthHelper.JsonOptions);

    private async Task BackdateAsync(Guid fileId, TimeSpan age)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var createdAt = DateTimeOffset.UtcNow - age;
        await db.StoredFiles.Where(f => f.Id == fileId).ExecuteUpdateAsync(set => set.SetProperty(f => f.CreatedAt, createdAt));
    }

    private async Task MakeDueAsync(Guid fileId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var due = DateTimeOffset.UtcNow.AddSeconds(-1);
        await db.StoredFiles.Where(f => f.Id == fileId).ExecuteUpdateAsync(set => set.SetProperty(f => f.NextAttemptAtUtc, due));
    }

    private async Task<MediaFileStatus> StatusAsync(Guid fileId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().StoredFiles.AsNoTracking().Where(f => f.Id == fileId).Select(f => f.Status).SingleAsync();
    }

    private async Task<Guid> QueueFileAsync(StoragePartition partition, DateTimeOffset queuedAt)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var id = Guid.NewGuid();
        var file = Erp.Modules.Core.Entities.StoredFile.CreatePendingUpload(
            id, partition, new MediaScope(MediaScopeTypes.Consultation, Guid.NewGuid()), Guid.NewGuid(), MediaKind.Pdf,
            "q.pdf", "application/pdf", 10, null, StorageKeys.Quarantine(partition.Kind, partition.Id, id), DateTimeOffset.UtcNow.AddMinutes(15));
        file.ConfirmUploaded(10, DateTimeOffset.UtcNow);
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync();
        await db.StoredFiles.Where(f => f.Id == id).ExecuteUpdateAsync(set => set.SetProperty(f => f.QueuedAtUtc, queuedAt));
        return id;
    }
}
