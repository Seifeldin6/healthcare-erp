using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Handlers;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

// Task 26c: final review findings M-08, M-09, M-10 and M-12.
[Collection("IntegrationTests")]
public class RemainingReviewFindingsTests
{
    private static readonly TimeSpan BlockedWindow = TimeSpan.FromMilliseconds(700);

    private readonly ErpTestWebApplicationFactory _factory;

    public RemainingReviewFindingsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task M08_PatientCancel_WaitsForAFirstConsultantMessageInFlight_AndIsNotRefunded()
    {
        var s = new ScenarioHelper(_factory);
        var paid = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        await ConsultationEndpoints.LockConsultationRowAsync(db, paid.ConsultationId, exclusive: false, CancellationToken.None);
        db.ChatMessages.Add(ChatMessage.Create(paid.ChatRoomId, paid.ConsultantUserId, ChatSenderRole.Consultant, ChatMessageType.Text, "Hello, I am reviewing your case", null));
        await db.SaveChangesAsync();

        var cancel = paid.Patient.Client.PostAsJsonAsync(
            $"/api/consultations/{paid.ConsultationId}/cancel", new ConsultationEndpoints.CancelConsultationRequest("Changed my mind"), TestAuthHelper.JsonOptions);
        await Task.Delay(BlockedWindow);
        Assert.False(cancel.IsCompleted);

        await tx.CommitAsync();
        var response = await cancel;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var check = _factory.Services.CreateScope();
        var coreDb = check.ServiceProvider.GetRequiredService<CoreDbContext>();
        var payment = await coreDb.Payments.AsNoTracking()
            .SingleAsync(p => p.ReferenceModule == ModuleNames.Consultations && p.ReferenceEntityId == paid.ConsultationId && p.Status != PaymentStatus.Failed);
        Assert.Equal(PaymentStatus.Paid, payment.Status);
    }

    [Fact]
    public async Task M08_ConsultantMessage_WaitsForACancellationInFlight_AndIsRefused()
    {
        var s = new ScenarioHelper(_factory);
        var paid = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        await ConsultationEndpoints.LockConsultationRowAsync(db, paid.ConsultationId, exclusive: true, CancellationToken.None);
        var consultation = await db.Consultations.SingleAsync(c => c.Id == paid.ConsultationId);
        consultation.Cancel("Patient cancelled", paid.Patient.UserId);
        await db.SaveChangesAsync();

        var send = paid.Consultant.PostAsJsonAsync(
            $"/api/consultations/{paid.ConsultationId}/messages", new ConsultationEndpoints.SendChatMessageRequest("Hello"), TestAuthHelper.JsonOptions);
        await Task.Delay(BlockedWindow);
        Assert.False(send.IsCompleted);

        await tx.CommitAsync();
        await ScenarioHelper.AssertErrorAsync(await send, HttpStatusCode.Conflict, "CHAT_CLOSED");

        using var check = _factory.Services.CreateScope();
        var checkDb = check.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        Assert.False(await checkDb.ChatMessages.AnyAsync(m => m.ChatRoomId == paid.ChatRoomId && m.SenderUserId == paid.ConsultantUserId));
    }

    [Fact]
    public async Task M10_ConcurrentVisitCompletions_KeepEveryMedicationEntry()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var visitIds = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList();

        await Task.WhenAll(visitIds.Select(async visitId =>
        {
            using var scope = _factory.Services.CreateScope();
            var handler = new HospitalVisitCompletedHandler(scope.ServiceProvider.GetRequiredService<CoreDbContext>());
            await handler.Handle(new HospitalVisitCompletedIntegrationEvent(
                visitId, Guid.NewGuid(), patient.PatientId, Guid.NewGuid(), "Center", Guid.NewGuid(), "Dr. Test", "General", DateTimeOffset.UtcNow,
                "J06.9", "RX-1", "[{\"name\":\"Paracetamol\"}]", DateTimeOffset.UtcNow), CancellationToken.None);
        }));

        using var check = _factory.Services.CreateScope();
        var summary = await check.ServiceProvider.GetRequiredService<CoreDbContext>().PatientClinicalSummaries.AsNoTracking()
            .SingleAsync(x => x.PatientId == patient.PatientId);
        foreach (var visitId in visitIds)
            Assert.Contains(visitId.ToString(), summary.ActiveMedicationsJson);
    }

    [Fact]
    public async Task M10_PatientEdit_WaitsForAHandler_AndAStaleRowVersionIsRefused()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var read = (await patient.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>("/api/core/patients/me/clinical-summary", TestAuthHelper.JsonOptions))!;
        Assert.NotNull(read.ClinicalSummary.RowVersion);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        await ClinicalSummaryLock.AcquireAsync(db, patient.PatientId, CancellationToken.None);
        var held = await db.PatientClinicalSummaries.SingleAsync(x => x.PatientId == patient.PatientId);
        held.Update(held.AllergiesJson, held.ChronicConditionsJson, "[{\"name\":\"Added by a visit\"}]", held.ActiveHerbalPrescriptionsJson, held.MajorSurgeriesJson);
        await db.SaveChangesAsync();

        var edit = patient.Client.PutAsJsonAsync("/api/core/patients/me/clinical-summary",
            new PatientEndpoints.UpdateClinicalSummaryRequest("[]", "[]", "[]", "[]", ExpectedRowVersion: read.ClinicalSummary.RowVersion), TestAuthHelper.JsonOptions);
        await Task.Delay(BlockedWindow);
        Assert.False(edit.IsCompleted);

        await tx.CommitAsync();
        await ScenarioHelper.AssertErrorAsync(await edit, HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT");

        var fresh = (await patient.Client.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>("/api/core/patients/me/clinical-summary", TestAuthHelper.JsonOptions))!;
        Assert.Contains("Added by a visit", fresh.ClinicalSummary.ActiveMedicationsJson);
        var retry = await patient.Client.PutAsJsonAsync("/api/core/patients/me/clinical-summary",
            new PatientEndpoints.UpdateClinicalSummaryRequest("[]", "[]", fresh.ClinicalSummary.ActiveMedicationsJson, "[]", ExpectedRowVersion: fresh.ClinicalSummary.RowVersion), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }
}
