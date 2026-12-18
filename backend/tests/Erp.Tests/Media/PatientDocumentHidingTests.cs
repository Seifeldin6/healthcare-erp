using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Erp.Tests.Media;

[Collection("IntegrationTests")]
public class PatientDocumentHidingTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public PatientDocumentHidingTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PatientHidesOwnDocument_FileKeptUntilRetention_ThenPurged_ChatFileNeverTouched()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var otherPatient = await s.RegisterPatientAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var doctor = await s.LoginAsync("doctor@erp.local");

        var chat = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "rash.png", "image/png", MediaTestHelper.Png(8, 8));
        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, chat.File.Id));
        var saved = await c.Patient.Client.PostAsJsonAsync(
            $"/api/v1/consultations/{c.ConsultationId}/attachments/{chat.File.Id}/save-to-documents",
            new ConsultationEndpoints.SaveAttachmentToDocumentsRequest("Rash photo"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var document = (await saved.Content.ReadFromJsonAsync<PatientDocumentInfo>(TestAuthHelper.JsonOptions))!;
        var path = $"/api/v1/core/patients/me/documents/{document.Id}";

        // Only the owning patient can hide it: another patient does not see it, staff and SuperAdmin are refused
        await ScenarioHelper.AssertErrorAsync(await otherPatient.Client.DeleteAsync(path), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await c.Consultant.DeleteAsync(path), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await doctor.DeleteAsync(path), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await superAdmin.DeleteAsync(path), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await c.Patient.Client.GetAsync(path)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await c.Patient.Client.DeleteAsync(path)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await c.Patient.Client.GetAsync(path), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await c.Patient.Client.DeleteAsync(path), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
        var mine = await c.Patient.Client.GetFromJsonAsync<PagedResult<PatientDocumentEndpoints.PatientDocumentResponse>>("/api/v1/core/patients/me/documents", TestAuthHelper.JsonOptions);
        Assert.DoesNotContain(mine!.Items, d => d.Id == document.Id);
        await ScenarioHelper.AssertErrorAsync(await c.Patient.Client.PostAsJsonAsync(
            $"/api/v1/consultations/{c.ConsultationId}/attachments/from-document",
            new ConsultationEndpoints.AttachFromDocumentRequest(document.Id),
            TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");

        string objectKey;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.HidePatientDocument && a.EntityId == document.Id.ToString());
            Assert.Equal(c.Patient.UserId, audit.UserId);
            var file = await db.StoredFiles.AsNoTracking().SingleAsync(f => f.Id == document.File.Id);
            Assert.NotNull(file.HiddenAtUtc);
            Assert.Equal(MediaFileStatus.Ready, file.Status);
            objectKey = file.ObjectKey!;

            // Without a retention period nothing is purged; before the period ends the file stays
            Assert.Equal(0, await Purger(scope, null).PurgeDueAsync(DateTimeOffset.UtcNow.AddYears(5), CancellationToken.None));
            await Purger(scope, 30).PurgeDueAsync(DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(MediaFileStatus.Ready, (await db.StoredFiles.AsNoTracking().SingleAsync(f => f.Id == document.File.Id)).Status);
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<IFileStorageService>().GetInfoAsync(objectKey));

            // After the period the objects are deleted and the row stays as Purged
            Assert.True(await Purger(scope, 30).PurgeDueAsync(DateTimeOffset.UtcNow.AddDays(31), CancellationToken.None) >= 1);
            var purged = await db.StoredFiles.AsNoTracking().SingleAsync(f => f.Id == document.File.Id);
            Assert.Equal(MediaFileStatus.Purged, purged.Status);
            Assert.NotNull(purged.PurgedAtUtc);
            Assert.Null(purged.ObjectKey);
            Assert.Null(await scope.ServiceProvider.GetRequiredService<IFileStorageService>().GetInfoAsync(objectKey));

            // The chat file it was saved from is part of the medical record and is untouched
            var original = await db.StoredFiles.AsNoTracking().SingleAsync(f => f.Id == chat.File.Id);
            Assert.Equal(MediaFileStatus.Ready, original.Status);
            Assert.Null(original.HiddenAtUtc);
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<IFileStorageService>().GetInfoAsync(original.ObjectKey!));

            var tracked = await db.StoredFiles.SingleAsync(f => f.Id == chat.File.Id);
            Assert.Throws<DomainException>(() => tracked.HideAsPatientDocument(DateTimeOffset.UtcNow));
        }

        var attachment = await c.Patient.Client.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(
            $"/api/v1/consultations/{c.ConsultationId}/attachments/{chat.File.Id}", TestAuthHelper.JsonOptions);
        Assert.NotNull(attachment!.Links);
        Assert.Equal(MediaTestHelper.Png(8, 8).Length > 0, (await _factory.CreateClient().GetByteArrayAsync(attachment.Links!.Url)).Length > 0);
    }

    [Fact]
    public async Task HeicQueuedBeforeTheSwitchWasTurnedOff_IsRejectedByTheWorker()
    {
        var heicFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Media:HeicEnabled"] = "true" })));
        var s = new ScenarioHelper(heicFactory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, heicFactory);

        // An ISO-BMFF header with the HEIC brand passes the signature check; the worker then refuses HEIC when it is off.
        var heicHeader = new byte[] { 0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'c', 0, 0, 0, 0, (byte)'m', (byte)'i', (byte)'f', (byte)'1', (byte)'h', (byte)'e', (byte)'i', (byte)'c' };
        var uploaded = await MediaTestHelper.UploadAndConfirmAsync(heicFactory, c.Patient.Client, c.ConsultationId, "photo.heic", "image/heic", heicHeader);
        Assert.Equal(MediaFileStatus.Rejected, await MediaTestHelper.ProcessAsync(heicFactory.Services, uploaded.File.Id, limits: new MediaOptions { HeicEnabled = false }));

        using var scope = heicFactory.Services.CreateScope();
        var file = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().StoredFiles.AsNoTracking().SingleAsync(f => f.Id == uploaded.File.Id);
        Assert.Equal(MediaRejectionCodes.InvalidFileType, file.RejectionCode);
    }

    private static HiddenDocumentPurger Purger(IServiceScope scope, int? retentionDays)
        => new(
            scope.ServiceProvider.GetRequiredService<CoreDbContext>(),
            scope.ServiceProvider.GetRequiredService<IFileStorageService>(),
            Options.Create(new MediaOptions { HiddenDocumentRetentionDays = retentionDays }),
            NullLogger<HiddenDocumentPurger>.Instance);
}
