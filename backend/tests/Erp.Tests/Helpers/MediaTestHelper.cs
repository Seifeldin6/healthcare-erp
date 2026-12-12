using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Erp.Api;
using Erp.MediaWorker;
using Erp.MediaWorker.Processing;
using Erp.MediaWorker.Queue;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Messaging;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Xunit;

namespace Erp.Tests.Helpers;

public sealed record PaidConsultationContext(
    Guid ConsultationId,
    Guid ChatRoomId,
    PatientScenario Patient,
    HttpClient Consultant,
    Guid ConsultantUserId,
    string PatientToken,
    string ConsultantToken);

public sealed class FakeMalwareScanner : IMalwareScanner
{
    public Func<string, ScanResult> Verdict { get; set; } = _ => new ScanResult(false, null);

    public int Calls { get; private set; }

    public Task<ScanResult> ScanAsync(string filePath, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Verdict(filePath));
    }
}

public static class MediaTestHelper
{
    public static async Task<PaidConsultationContext> CreatePaidConsultationAsync(ScenarioHelper s, WebApplicationFactory<Program> factory)
    {
        var patient = await s.RegisterPatientAsync();
        var consultantLogin = await TestAuthHelper.LoginAsync(s.Root, "consultant@erp.local");
        var consultant = TestAuthHelper.CreateAuthenticatedClient(factory, consultantLogin.AccessToken);

        var create = await patient.Client.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Skin rash for a week", true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var consultation = (await create.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;

        var accept = await consultant.PostAsJsonAsync($"/api/consultations/{consultation.Id}/accept", new ConsultationEndpoints.AcceptConsultationRequest(null), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        var pay = await patient.Client.PostAsJsonAsync("/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, consultation.AgreedFeeAmount), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);

        var detail = (await patient.Client.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions))!;
        return new PaidConsultationContext(
            consultation.Id,
            detail.ChatRoomId!.Value,
            patient,
            consultant,
            consultantLogin.UserId,
            patient.Client.DefaultRequestHeaders.Authorization!.Parameter!,
            consultantLogin.AccessToken);
    }

    public static Task<HttpResponseMessage> RequestUploadAsync(HttpClient client, Guid consultationId, string fileName, string contentType, long sizeBytes, int? durationSeconds = null, Guid? fileId = null)
        => client.PostAsJsonAsync(
            $"/api/v1/consultations/{consultationId}/attachments/uploads",
            new ConsultationEndpoints.RequestAttachmentUploadRequest(fileName, contentType, sizeBytes, durationSeconds, fileId),
            TestAuthHelper.JsonOptions);

    public static async Task<ConsultationEndpoints.AttachmentUploadTicketResponse> RequestUploadOkAsync(HttpClient client, Guid consultationId, string fileName, string contentType, long sizeBytes)
    {
        var response = await RequestUploadAsync(client, consultationId, fileName, contentType, sizeBytes);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ConsultationEndpoints.AttachmentUploadTicketResponse>(TestAuthHelper.JsonOptions))!;
    }

    // Sends the bytes straight to the signed link, like a mobile client; no bearer token is involved.
    public static Task<HttpResponseMessage> PutAsync(HttpClient anonymous, MediaUploadTicket ticket, byte[] bytes, string? contentType = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(ticket.UploadMethod), ticket.UploadUrl)
        {
            Content = new ByteArrayContent(bytes)
        };
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType ?? ticket.UploadHeaders["Content-Type"]);
        return anonymous.SendAsync(request);
    }

    public static async Task<ConsultationEndpoints.AttachmentResponse> UploadAndConfirmAsync(
        WebApplicationFactory<Program> factory, HttpClient client, Guid consultationId, string fileName, string contentType, byte[] bytes)
    {
        var ticket = await RequestUploadOkAsync(client, consultationId, fileName, contentType, bytes.Length);
        var put = await PutAsync(factory.CreateClient(), ticket.Upload, bytes);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var confirm = await client.PostAsync($"/api/v1/consultations/{consultationId}/attachments/{ticket.Upload.FileId}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var confirmed = (await confirm.Content.ReadFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(nameof(MediaFileStatus.Queued), confirmed.File.Status);
        return confirmed;
    }

    // One media worker pass restricted to the given file: claim, process with the real image and media tools (or the
    // given fakes), and deliver the integration events right away.
    public static async Task<MediaFileStatus?> ProcessAsync(
        IServiceProvider services,
        Guid fileId,
        IMalwareScanner? scanner = null,
        MediaOptions? limits = null,
        IMediaTools? mediaTools = null,
        MediaWorkerOptions? workerOptions = null)
    {
        using var collector = IntegrationEventCollector.BeginScope();
        using var scope = services.CreateScope();
        var options = workerOptions ?? new MediaWorkerOptions { MalwareScanner = MalwareScannerModes.None };

        var claimed = await new MediaJobQueue(scope.ServiceProvider.GetRequiredService<CoreDbContext>())
            .ClaimNextAsync(100, TimeSpan.FromMinutes(5), [fileId], CancellationToken.None);
        if (claimed is null)
            return null;

        var processor = CreateProcessor(scope.ServiceProvider, scanner, limits, mediaTools, options);
        var status = await processor.ProcessAsync(fileId, CancellationToken.None);
        await services.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(CancellationToken.None);
        return status;
    }

    public static MediaProcessor CreateProcessor(
        IServiceProvider scoped,
        IMalwareScanner? scanner = null,
        MediaOptions? limits = null,
        IMediaTools? mediaTools = null,
        MediaWorkerOptions? workerOptions = null)
    {
        var options = workerOptions ?? new MediaWorkerOptions { MalwareScanner = MalwareScannerModes.None };
        var timeout = TimeSpan.FromSeconds(60);
        return new MediaProcessor(
            scoped.GetRequiredService<CoreDbContext>(),
            scoped.GetRequiredService<IFileStorageService>(),
            scanner ?? new DisabledMalwareScanner(),
            mediaTools ?? new FfmpegMediaTools("ffprobe", "ffmpeg", timeout),
            new SkiaImageProcessor(),
            new HeifConvertConverter("heif-convert", timeout),
            new PdftoppmPreviewer("pdftoppm", timeout),
            Options.Create(limits ?? scoped.GetRequiredService<IOptions<MediaOptions>>().Value),
            Options.Create(options),
            NullLogger<MediaProcessor>.Instance);
    }

    public static byte[] MinimalPdf() => Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n" +
        "3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n");

    public static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // A JPEG with an EXIF block (orientation plus a fake GPS note) right after the SOI marker, like a phone photo.
    public static byte[] JpegWithExif(int width, int height, ushort orientation, string marker)
    {
        byte[] jpeg;
        using (var bitmap = new SKBitmap(width, height))
        {
            bitmap.Erase(SKColors.IndianRed);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
            jpeg = data.ToArray();
        }

        var tiff = new List<byte> { (byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, 0x01, 0x00 };
        tiff.AddRange([0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, (byte)(orientation >> 8), 0x00, 0x00]);
        tiff.AddRange([0x00, 0x00, 0x00, 0x00]);
        tiff.AddRange(Encoding.ASCII.GetBytes(marker));

        var payload = new List<byte>();
        payload.AddRange(Encoding.ASCII.GetBytes("Exif\0\0"));
        payload.AddRange(tiff);
        var length = payload.Count + 2;

        var result = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length };
        result.AddRange(payload);
        result.AddRange(jpeg.Skip(2));
        return result.ToArray();
    }

    public static bool Contains(byte[] haystack, string needle)
        => haystack.AsSpan().IndexOf(Encoding.ASCII.GetBytes(needle)) >= 0;
}
