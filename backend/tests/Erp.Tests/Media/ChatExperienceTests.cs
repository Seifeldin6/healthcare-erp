using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Endpoints;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Media;

[Collection("IntegrationTests")]
public class ChatExperienceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ErpTestWebApplicationFactory _factory;

    public ChatExperienceTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RestMessages_AreParticipantOnly_IdempotentByClientId_AndCarrySentDeliveredReadStates()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var stranger = await s.RegisterPatientAsync();
        var superAdmin = await s.LoginAsync("superadmin@erp.local");

        var clientId = Guid.NewGuid();
        var first = await Send(c.Patient.Client, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest("Is this rash serious?", Id: clientId));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var message = (await first.Content.ReadFromJsonAsync<ConsultationEndpoints.ChatMessageResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(clientId, message.Id);
        Assert.Equal("Sent", message.Status);
        Assert.Equal("Patient", message.SenderRole);

        await ScenarioHelper.AssertErrorAsync(await Send(c.Patient.Client, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest("again", Id: clientId)), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        await ScenarioHelper.AssertErrorAsync(await Send(c.Patient.Client, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest(null)), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await Send(c.Patient.Client, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest("x", MessageType: "SystemNotice")), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await Send(stranger.Client, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest("hi")), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await Send(superAdmin, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest("hi")), HttpStatusCode.Forbidden, "FORBIDDEN");

        // The sender's own receipts change nothing; the other participant's do
        var own = await (await c.Patient.Client.PostAsJsonAsync($"/api/v1/consultations/{c.ConsultationId}/messages/read", new ConsultationEndpoints.MarkMessagesRequest(), TestAuthHelper.JsonOptions))
            .Content.ReadFromJsonAsync<ConsultationEndpoints.MessagesMarkedResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal(0, own!.MarkedCount);

        var delivered = await (await c.Consultant.PostAsJsonAsync($"/api/v1/consultations/{c.ConsultationId}/messages/delivered", new ConsultationEndpoints.MarkMessagesRequest(), TestAuthHelper.JsonOptions))
            .Content.ReadFromJsonAsync<ConsultationEndpoints.MessagesMarkedResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal(1, delivered!.MarkedCount);
        Assert.Equal("Delivered", (await HistoryAsync(c.Patient.Client, c.ConsultationId)).Items.Single().Status);

        var read = await (await c.Consultant.PostAsJsonAsync($"/api/v1/consultations/{c.ConsultationId}/messages/read", new ConsultationEndpoints.MarkMessagesRequest(message.Id), TestAuthHelper.JsonOptions))
            .Content.ReadFromJsonAsync<ConsultationEndpoints.MessagesMarkedResponse>(TestAuthHelper.JsonOptions);
        Assert.Equal(1, read!.MarkedCount);
        var stored = (await HistoryAsync(c.Patient.Client, c.ConsultationId)).Items.Single();
        Assert.Equal("Read", stored.Status);
        Assert.True(stored.IsRead);
        Assert.NotNull(stored.DeliveredAtUtc);
        Assert.NotNull(stored.ReadAtUtc);

        // Content never changes after sending; receipts only touch the receipt columns
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        Assert.Equal("Is this rash serious?", (await db.ChatMessages.AsNoTracking().SingleAsync(m => m.Id == clientId)).MessageContent);
    }

    [Fact]
    public async Task History_PagesBackwardsWithACursor_NewestFirst()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        for (var i = 1; i <= 5; i++)
            Assert.Equal(HttpStatusCode.Created, (await Send(i % 2 == 0 ? c.Consultant : c.Patient.Client, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest($"message {i}"))).StatusCode);

        var page1 = await HistoryAsync(c.Patient.Client, c.ConsultationId, limit: 2);
        Assert.Equal(["message 5", "message 4"], page1.Items.Select(m => m.MessageContent));
        Assert.True(page1.HasMore);

        var page2 = await HistoryAsync(c.Patient.Client, c.ConsultationId, limit: 2, before: page1.NextBefore);
        Assert.Equal(["message 3", "message 2"], page2.Items.Select(m => m.MessageContent));

        var page3 = await HistoryAsync(c.Consultant, c.ConsultationId, limit: 2, before: page2.NextBefore);
        Assert.Equal(["message 1"], page3.Items.Select(m => m.MessageContent));
        Assert.False(page3.HasMore);
        Assert.Null(page3.NextBefore);

        // The full transcript endpoint keeps oldest-first paging (export with the consultation summary)
        var transcript = await c.Patient.Client.GetFromJsonAsync<PagedResult<ConsultationEndpoints.ChatMessageResponse>>(
            $"/api/v1/consultations/{c.ConsultationId}/messages?pageNumber=1&pageSize=10", TestAuthHelper.JsonOptions);
        Assert.Equal("message 1", transcript!.Items[0].MessageContent);
        Assert.Equal(5, transcript.TotalCount);
    }

    [Fact]
    public async Task Hub_TypingDeliveredAndAttachmentStatusEvents_ReachOnlyTheRoom()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var outsider = await s.RegisterPatientAsync();

        await using var patient = Connect(c.PatientToken);
        await using var consultant = Connect(c.ConsultantToken);
        await using var stranger = Connect(outsider.Client.DefaultRequestHeaders.Authorization!.Parameter!);
        var typing = Next(consultant, "UserTyping");
        var delivered = Next(patient, "MessagesDelivered");
        var status = Next(consultant, "AttachmentStatusChanged");
        var received = Next(consultant, "ReceiveMessage");

        await patient.StartAsync();
        await consultant.StartAsync();
        await stranger.StartAsync();
        await patient.InvokeAsync("JoinRoom", c.ChatRoomId);
        await consultant.InvokeAsync("JoinRoom", c.ChatRoomId);

        await patient.InvokeAsync("StartTyping", c.ChatRoomId);
        var typingEvent = await typing;
        Assert.True(typingEvent.GetProperty("isTyping").GetBoolean());
        Assert.Equal(c.Patient.UserId, typingEvent.GetProperty("userId").GetGuid());
        await patient.InvokeAsync("StopTyping", c.ChatRoomId);

        var denied = await Assert.ThrowsAsync<HubException>(() => stranger.InvokeAsync("StartTyping", c.ChatRoomId));
        Assert.Contains("Access denied", denied.Message);

        // A file shared before the scan finished: the room learns when it is ready
        var uploaded = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "scan.png", "image/png", MediaTestHelper.Png(10, 10));
        await patient.InvokeAsync("SendMessage", c.ChatRoomId, "see the scan", "File", uploaded.AttachmentUrl);
        var receivedMessage = await received;
        Assert.Equal("Image", receivedMessage.GetProperty("messageType").GetString());
        Assert.Equal("Queued", receivedMessage.GetProperty("attachment").GetProperty("status").GetString());

        await consultant.InvokeAsync("MarkMessagesDelivered", c.ChatRoomId);
        Assert.Equal(1, (await delivered).GetProperty("markedCount").GetInt32());

        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, uploaded.File.Id));
        var statusEvent = await status;
        Assert.Equal(uploaded.File.Id, statusEvent.GetProperty("fileId").GetGuid());
        Assert.Equal("Ready", statusEvent.GetProperty("status").GetString());
    }

    [Fact]
    public async Task PatientDocuments_SaveFromChat_AttachToChat_AndStayPrivate()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var otherPatient = await s.RegisterPatientAsync();

        var shared = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Consultant, c.ConsultationId, "diet-plan.pdf", "application/pdf", MediaTestHelper.MinimalPdf());
        var savePath = $"/api/v1/consultations/{c.ConsultationId}/attachments/{shared.File.Id}/save-to-documents";

        await ScenarioHelper.AssertErrorAsync(await c.Patient.Client.PostAsJsonAsync(savePath, new ConsultationEndpoints.SaveAttachmentToDocumentsRequest("Diet plan"), TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "ATTACHMENT_NOT_READY");
        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, shared.File.Id));

        await ScenarioHelper.AssertErrorAsync(await c.Consultant.PostAsJsonAsync(savePath, new ConsultationEndpoints.SaveAttachmentToDocumentsRequest(), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await otherPatient.Client.PostAsJsonAsync(savePath, new ConsultationEndpoints.SaveAttachmentToDocumentsRequest(), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");

        var saved = await c.Patient.Client.PostAsJsonAsync(savePath, new ConsultationEndpoints.SaveAttachmentToDocumentsRequest("Diet plan"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var document = (await saved.Content.ReadFromJsonAsync<PatientDocumentInfo>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Diet plan", document.Title);
        Assert.Equal("ConsultationChat", document.Source);
        Assert.Equal(c.ConsultationId, document.SourceConsultationId);
        Assert.Equal("Ready", document.File.Status);
        Assert.NotEqual(shared.File.Id, document.File.Id);

        var mine = await c.Patient.Client.GetFromJsonAsync<PagedResult<PatientDocumentEndpoints.PatientDocumentResponse>>("/api/v1/core/patients/me/documents", TestAuthHelper.JsonOptions);
        Assert.Contains(mine!.Items, d => d.Id == document.Id);
        var theirs = await otherPatient.Client.GetFromJsonAsync<PagedResult<PatientDocumentEndpoints.PatientDocumentResponse>>("/api/v1/core/patients/me/documents", TestAuthHelper.JsonOptions);
        Assert.DoesNotContain(theirs!.Items, d => d.Id == document.Id);
        await ScenarioHelper.AssertErrorAsync(await otherPatient.Client.GetAsync($"/api/v1/core/patients/me/documents/{document.Id}"), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await c.Consultant.GetAsync("/api/v1/core/patients/me/documents"), HttpStatusCode.Forbidden, "FORBIDDEN");

        var detail = await c.Patient.Client.GetFromJsonAsync<PatientDocumentEndpoints.PatientDocumentResponse>($"/api/v1/core/patients/me/documents/{document.Id}", TestAuthHelper.JsonOptions);
        Assert.Equal(MediaTestHelper.MinimalPdf(), await _factory.CreateClient().GetByteArrayAsync(detail!.Links!.Url));

        // Attach the saved document to another consultation of the same patient: a ready copy in that consultation
        var next = await NewPaidConsultationForAsync(c.Patient);
        var attachPath = $"/api/v1/consultations/{next.ConsultationId}/attachments/from-document";
        await ScenarioHelper.AssertErrorAsync(await otherPatient.Client.PostAsJsonAsync(attachPath, new ConsultationEndpoints.AttachFromDocumentRequest(document.Id), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await c.Patient.Client.PostAsJsonAsync(attachPath, new ConsultationEndpoints.AttachFromDocumentRequest(Guid.NewGuid()), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");

        var otherDocument = await UploadDocumentAsync(otherPatient, "id-card.png", "image/png", MediaTestHelper.Png(6, 6));
        await ScenarioHelper.AssertErrorAsync(await c.Patient.Client.PostAsJsonAsync(attachPath, new ConsultationEndpoints.AttachFromDocumentRequest(otherDocument), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");

        var attached = await c.Patient.Client.PostAsJsonAsync(attachPath, new ConsultationEndpoints.AttachFromDocumentRequest(document.Id), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
        var attachment = (await attached.Content.ReadFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal("Ready", attachment.File.Status);
        Assert.Equal(c.Patient.UserId, attachment.File.UploadedByUserId);

        var message = await Send(c.Patient.Client, next.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest("Plan from my last visit", attachment.File.Id));
        Assert.Equal(HttpStatusCode.Created, message.StatusCode);
        var linked = await next.Consultant.GetFromJsonAsync<ConsultationEndpoints.AttachmentResponse>(attachment.AttachmentUrl, TestAuthHelper.JsonOptions);
        Assert.NotNull(linked!.Links);
    }

    [Fact]
    public async Task PatientDocuments_DirectUpload_FollowsTheSamePipeline()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();

        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync("/api/v1/core/patients/me/documents/uploads",
            new PatientDocumentEndpoints.RequestDocumentUploadRequest("virus.exe", "application/x-msdownload", 10), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "INVALID_FILE_TYPE");

        var documentId = await UploadDocumentAsync(patient, "blood-test.pdf", "application/pdf", MediaTestHelper.MinimalPdf());
        var queued = await patient.Client.GetFromJsonAsync<PatientDocumentEndpoints.PatientDocumentResponse>($"/api/v1/core/patients/me/documents/{documentId}", TestAuthHelper.JsonOptions);
        Assert.Equal("Queued", queued!.File.Status);
        Assert.Null(queued.Links);

        Assert.Equal(MediaFileStatus.Ready, await MediaTestHelper.ProcessAsync(_factory.Services, queued.File.Id));
        var ready = await patient.Client.GetFromJsonAsync<PatientDocumentEndpoints.PatientDocumentResponse>($"/api/v1/core/patients/me/documents/{documentId}", TestAuthHelper.JsonOptions);
        Assert.Equal("blood-test.pdf", ready!.Title);
        Assert.NotNull(ready.Links);
    }

    [Fact]
    public async Task PrescriptionPdf_MustBeAPdfTheConsultantUploadedToThisConsultation()
    {
        var s = new ScenarioHelper(_factory);
        var c = await MediaTestHelper.CreatePaidConsultationAsync(s, _factory);
        var patientFile = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Patient.Client, c.ConsultationId, "my.pdf", "application/pdf", MediaTestHelper.MinimalPdf());
        var image = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Consultant, c.ConsultationId, "rx.png", "image/png", MediaTestHelper.Png(5, 5));
        var rxPdf = await MediaTestHelper.UploadAndConfirmAsync(_factory, c.Consultant, c.ConsultationId, "rx.pdf", "application/pdf", MediaTestHelper.MinimalPdf());

        foreach (var reference in new[] { patientFile.AttachmentUrl, image.AttachmentUrl, $"/api/v1/consultations/{c.ConsultationId}/attachments/{Guid.NewGuid()}" })
            await ScenarioHelper.AssertErrorAsync(await Prescribe(c, reference), HttpStatusCode.BadRequest, "INVALID_ATTACHMENT");

        var issued = await Prescribe(c, rxPdf.AttachmentUrl.Replace("/api/v1/", "/api/"));
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var prescription = (await issued.Content.ReadFromJsonAsync<ConsultationEndpoints.PrescriptionResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(rxPdf.AttachmentUrl, prescription.PdfDocumentUrl);

        // After completion, history and files stay readable to the participants; new uploads are refused
        Assert.Equal(HttpStatusCode.OK, (await c.Patient.Client.GetAsync(rxPdf.AttachmentUrl)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await MediaTestHelper.RequestUploadAsync(c.Consultant, c.ConsultationId, "late.pdf", "application/pdf", 10), HttpStatusCode.Conflict, "CHAT_CLOSED");
        await ScenarioHelper.AssertErrorAsync(await Send(c.Patient.Client, c.ConsultationId, new ConsultationEndpoints.SendChatMessageRequest("thanks")), HttpStatusCode.Conflict, "CHAT_CLOSED");
    }

    private static Task<HttpResponseMessage> Prescribe(PaidConsultationContext c, string pdfReference)
        => c.Consultant.PostAsJsonAsync(
            $"/api/v1/consultations/{c.ConsultationId}/prescriptions",
            new ConsultationEndpoints.IssuePrescriptionRequest(
                "Contact dermatitis",
                [new ConsultationEndpoints.CreatePrescriptionItemRequest("Medication", null, "Hydrocortisone 1% cream", "Thin layer", "Twice daily", "7 days")],
                DurationDays: 7,
                PdfDocumentUrl: pdfReference),
            TestAuthHelper.JsonOptions);

    private async Task<Guid> UploadDocumentAsync(PatientScenario patient, string fileName, string contentType, byte[] bytes)
    {
        var request = await patient.Client.PostAsJsonAsync("/api/v1/core/patients/me/documents/uploads",
            new PatientDocumentEndpoints.RequestDocumentUploadRequest(fileName, contentType, bytes.Length), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, request.StatusCode);
        var ticket = (await request.Content.ReadFromJsonAsync<PatientDocumentEndpoints.DocumentUploadResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(HttpStatusCode.OK, (await MediaTestHelper.PutAsync(_factory.CreateClient(), ticket.Upload, bytes)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsync($"/api/v1/core/patients/me/documents/{ticket.DocumentId}/confirm", null)).StatusCode);
        return ticket.DocumentId;
    }

    private async Task<PaidConsultationContext> NewPaidConsultationForAsync(PatientScenario patient)
    {
        var s = new ScenarioHelper(_factory);
        var consultantLogin = await TestAuthHelper.LoginAsync(s.Root, "consultant@erp.local");
        var consultant = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.AccessToken);
        var create = await patient.Client.PostAsJsonAsync("/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Follow-up on the rash", true), TestAuthHelper.JsonOptions);
        var consultation = (await create.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"/api/consultations/{consultation.Id}/accept", new ConsultationEndpoints.AcceptConsultationRequest(null), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsJsonAsync("/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, consultation.AgreedFeeAmount), TestAuthHelper.JsonOptions)).StatusCode);
        var detail = (await patient.Client.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions))!;
        return new PaidConsultationContext(consultation.Id, detail.ChatRoomId!.Value, patient, consultant, consultantLogin.UserId,
            patient.Client.DefaultRequestHeaders.Authorization!.Parameter!, consultantLogin.AccessToken);
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, Guid consultationId, ConsultationEndpoints.SendChatMessageRequest request)
        => client.PostAsJsonAsync($"/api/v1/consultations/{consultationId}/messages", request, TestAuthHelper.JsonOptions);

    private static async Task<ConsultationEndpoints.ChatHistoryPage> HistoryAsync(HttpClient client, Guid consultationId, int? limit = null, Guid? before = null)
    {
        var query = new List<string>();
        if (limit.HasValue)
            query.Add($"limit={limit}");
        if (before.HasValue)
            query.Add($"before={before}");
        var url = $"/api/v1/consultations/{consultationId}/messages/history" + (query.Count > 0 ? "?" + string.Join("&", query) : string.Empty);
        return (await client.GetFromJsonAsync<ConsultationEndpoints.ChatHistoryPage>(url, TestAuthHelper.JsonOptions))!;
    }

    private HubConnection Connect(string token)
    {
        var server = _factory.Server;
        return new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "/hubs/consultation"), o =>
            {
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }

    private static Task<JsonElement> Next(HubConnection connection, string method)
    {
        var source = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>(method, value => source.TrySetResult(value));
        return source.Task.WaitAsync(Wait);
    }
}
