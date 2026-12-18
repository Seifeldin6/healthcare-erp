using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Endpoints;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Xunit;

namespace Erp.Tests.Integration;

// End-to-end hub tests with the real SignalR client package over the in-memory test server.
[Collection("IntegrationTests")]
public class SignalRClientTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private readonly ErpTestWebApplicationFactory _factory;

    public SignalRClientTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ParticipantsJoinOnlyTheirRoom_SendAndReceive_AndReadReceiptsReachTheSender()
    {
        var s = new ScenarioHelper(_factory);
        var consultation = await StartConsultationAsync(s);
        var outsider = await s.RegisterPatientAsync();

        await using var patient = Connect("/hubs/consultation", consultation.PatientToken);
        await using var consultant = Connect("/hubs/consultation", consultation.ConsultantToken);
        await using var stranger = Connect("/hubs/consultation", TokenOf(outsider.Client));

        var received = Next<JsonElement>(consultant, "ReceiveMessage");
        var strangerReceived = Next<JsonElement>(stranger, "ReceiveMessage");

        await patient.StartAsync();
        await consultant.StartAsync();
        await stranger.StartAsync();

        var joined = Next<JsonElement>(patient, "JoinedRoom");
        await patient.InvokeAsync("JoinRoom", consultation.ChatRoomId);
        Assert.Equal(consultation.ChatRoomId, (await joined).GetProperty("chatRoomId").GetGuid());
        await consultant.InvokeAsync("JoinRoom", consultation.ChatRoomId);

        var denied = await Assert.ThrowsAsync<HubException>(() => stranger.InvokeAsync("JoinRoom", consultation.ChatRoomId));
        Assert.Contains("Access denied", denied.Message);
        var missing = await Assert.ThrowsAsync<HubException>(() => stranger.InvokeAsync("JoinRoom", Guid.NewGuid()));
        Assert.Contains("not found", missing.Message);
        var deniedSend = await Assert.ThrowsAsync<HubException>(() => stranger.InvokeAsync("SendMessage", consultation.ChatRoomId, "hello", "Text", null));
        Assert.Contains("Access denied", deniedSend.Message);

        await patient.InvokeAsync("SendMessage", consultation.ChatRoomId, "I have a headache", "Text", null);
        var message = await received;
        Assert.Equal("I have a headache", message.GetProperty("messageContent").GetString());
        Assert.Equal("Patient", message.GetProperty("senderRole").GetString());

        // The stranger never joined, so the broadcast never reaches the connection
        await Task.Delay(500);
        Assert.False(strangerReceived.IsCompleted);

        var readReceipt = Next<JsonElement>(patient, "MessagesRead");
        await consultant.InvokeAsync("MarkMessagesRead", consultation.ChatRoomId);
        var receipt = await readReceipt;
        Assert.Equal(1, receipt.GetProperty("markedCount").GetInt32());
    }

    [Fact]
    public async Task RoomCloses_WhenPrescriptionCompletesTheConsultation_AndMessagesAreRefused()
    {
        var s = new ScenarioHelper(_factory);
        var consultation = await StartConsultationAsync(s);

        await using var patient = Connect("/hubs/consultation", consultation.PatientToken);
        var issued = Next<JsonElement>(patient, "PrescriptionIssued");
        await patient.StartAsync();
        await patient.InvokeAsync("JoinRoom", consultation.ChatRoomId);

        var consultant = TestAuthHelper.CreateAuthenticatedClient(_factory, consultation.ConsultantToken);
        var rx = await consultant.PostAsJsonAsync(
            $"/api/consultations/{consultation.ConsultationId}/prescriptions",
            new ConsultationEndpoints.IssuePrescriptionRequest(
                "Tension headache",
                [new ConsultationEndpoints.CreatePrescriptionItemRequest("Herb", null, "Chamomile", "2g infusion", "Nightly", "14 days")],
                DurationDays: 14),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, rx.StatusCode);

        var closed = await issued;
        Assert.True(closed.GetProperty("isChatClosed").GetBoolean());

        var refused = await Assert.ThrowsAsync<HubException>(() => patient.InvokeAsync("SendMessage", consultation.ChatRoomId, "one more thing", "Text", null));
        Assert.Contains("closed", refused.Message);
    }

    [Fact]
    public async Task VideoEvents_CarryNoRoomOrToken_AndCancellationEndsTheCallForTheRoom()
    {
        var s = new ScenarioHelper(_factory);
        var consultation = await StartConsultationAsync(s);

        await using var patient = Connect("/hubs/consultation", consultation.PatientToken);
        var started = Next<JsonElement>(patient, "VideoCallStarted");
        var incoming = Next<JsonElement>(patient, "IncomingVideoCall");
        var ended = Next<JsonElement>(patient, "VideoCallEnded");
        await patient.StartAsync();
        await patient.InvokeAsync("JoinRoom", consultation.ChatRoomId);

        var consultant = TestAuthHelper.CreateAuthenticatedClient(_factory, consultation.ConsultantToken);
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{consultation.ConsultationId}/start-video", null)).StatusCode);

        foreach (var payload in new[] { await started, await incoming })
        {
            Assert.Equal(consultation.ConsultationId, payload.GetProperty("consultationId").GetGuid());
            Assert.Equal("Active", payload.GetProperty("status").GetString());
            Assert.False(payload.TryGetProperty("token", out _));
            Assert.False(payload.TryGetProperty("roomName", out _));
            Assert.False(payload.TryGetProperty("joinUrl", out _));
        }

        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultation.PatientToken);
        var cancel = await patientClient.PostAsJsonAsync(
            $"/api/consultations/{consultation.ConsultationId}/cancel", new ConsultationEndpoints.CancelConsultationRequest("Cannot continue"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        var end = await ended;
        Assert.Equal("Cancelled", end.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, end.GetProperty("endedAtUtc").ValueKind);
    }

    [Fact]
    public async Task NotificationHub_DeliversOnlyToTheRecipient_AndClosesWhenTheSessionIsRevoked()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var consultantToken = (await TestAuthHelper.LoginAsync(s.Root, "consultant@erp.local")).AccessToken;
        var patient = await s.RegisterPatientAsync();

        await using var consultantConnection = Connect("/hubs/notifications", consultantToken);
        await using var bystander = Connect("/hubs/notifications", TokenOf(tenant.Reception.Client));
        var requested = Next<JsonElement>(consultantConnection, "ReceiveNotification");
        var bystanderReceived = Next<JsonElement>(bystander, "ReceiveNotification");
        var bystanderClosed = ClosedSignal(bystander);
        await consultantConnection.StartAsync();
        await bystander.StartAsync();

        var create = await patient.Client.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Recurring migraines for two weeks.", true, 24),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var notification = await requested;
        Assert.Equal("CONSULTATION_REQUESTED", notification.GetProperty("type").GetString());
        await Task.Delay(300);
        Assert.False(bystanderReceived.IsCompleted);

        var deactivate = await tenant.TenantAdmin.Client.PatchAsJsonAsync(
            $"/api/tenant/staff/{tenant.Reception.UserId}/status",
            new TenantEndpoints.UpdateTenantStaffStatusRequest(false, "Left the clinic"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        await bystanderClosed.WaitAsync(Wait);
        Assert.Equal(HubConnectionState.Disconnected, bystander.State);

        await using var reconnect = Connect("/hubs/notifications", TokenOf(tenant.Reception.Client));
        await Assert.ThrowsAnyAsync<Exception>(() => reconnect.StartAsync());
    }

    [Fact]
    public async Task Hubs_RefuseAnonymousClients_AndAcceptTheTokenInTheQueryString()
    {
        var s = new ScenarioHelper(_factory);
        var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/hubs/consultation/negotiate?negotiateVersion=1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/hubs/notifications/negotiate?negotiateVersion=1", null)).StatusCode);

        var token = (await TestAuthHelper.LoginAsync(s.Root, "patient@erp.local")).AccessToken;
        var viaQuery = await anonymous.PostAsync($"/hubs/notifications/negotiate?negotiateVersion=1&access_token={Uri.EscapeDataString(token)}", null);
        Assert.Equal(HttpStatusCode.OK, viaQuery.StatusCode);

        await using var noToken = new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/consultation"), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        await Assert.ThrowsAnyAsync<Exception>(() => noToken.StartAsync());
    }

    private HubConnection Connect(string path, string token)
    {
        var server = _factory.Server;
        return new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, path), o =>
            {
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();
    }

    private static Task<T> Next<T>(HubConnection connection, string method)
    {
        var source = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<T>(method, value => source.TrySetResult(value));
        return source.Task.WaitAsync(Wait);
    }

    private static Task ClosedSignal(HubConnection connection)
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += _ =>
        {
            source.TrySetResult();
            return Task.CompletedTask;
        };
        return source.Task;
    }

    private static string TokenOf(HttpClient client) => client.DefaultRequestHeaders.Authorization!.Parameter!;

    private sealed record StartedConsultation(Guid ConsultationId, Guid ChatRoomId, string PatientToken, string ConsultantToken);

    private async Task<StartedConsultation> StartConsultationAsync(ScenarioHelper s)
    {
        var patient = await s.RegisterPatientAsync();
        var consultantLogin = await TestAuthHelper.LoginAsync(s.Root, "consultant@erp.local");
        var consultant = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.AccessToken);

        var create = await patient.Client.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Severe migraine attacks and sleep disturbances.", true, 24),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = (await create.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;

        var accept = await consultant.PostAsJsonAsync($"/api/consultations/{created.Id}/accept", new ConsultationEndpoints.AcceptConsultationRequest(150.00m), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);

        var pay = await patient.Client.PostAsJsonAsync("/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(created.Id, 150.00m), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);

        var detail = (await patient.Client.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{created.Id}", TestAuthHelper.JsonOptions))!;
        Assert.NotNull(detail.ChatRoomId);
        return new StartedConsultation(created.Id, detail.ChatRoomId.Value, TokenOf(patient.Client), consultantLogin.AccessToken);
    }
}
