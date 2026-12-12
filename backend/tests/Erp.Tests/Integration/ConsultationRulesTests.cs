using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Consultations.Services;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.SharedKernel.Enums;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class ConsultationRulesTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ConsultationRulesTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task FeeChange_WaitsForPatientApproval_RejectsNonPositiveFees_AndIsAudited()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();

        var consultation = await CreateInstantAsync(patient.Client);
        var listedFee = consultation.AgreedFeeAmount;
        var newFee = listedFee + 50m;

        await ScenarioHelper.AssertErrorAsync(await Accept(consultant, consultation.Id, 0m), HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await ScenarioHelper.AssertErrorAsync(await Accept(consultant, consultation.Id, -10m), HttpStatusCode.BadRequest, "INVALID_AMOUNT");

        var accepted = await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await Accept(consultant, consultation.Id, newFee));
        Assert.Equal("AwaitingFeeApproval", accepted.Status);
        Assert.Equal(newFee, accepted.AgreedFeeAmount);
        Assert.Equal(listedFee, accepted.RequestedFeeAmount);

        await ScenarioHelper.AssertErrorAsync(await Checkout(patient.Client, consultation.Id, newFee), HttpStatusCode.Conflict, "FEE_APPROVAL_REQUIRED");
        await ScenarioHelper.AssertErrorAsync(await Checkout(patient.Client, consultation.Id, listedFee), HttpStatusCode.Conflict, "FEE_APPROVAL_REQUIRED");
        await ScenarioHelper.AssertErrorAsync(await otherPatient.Client.PostAsync($"/api/consultations/{consultation.Id}/approve-fee", null), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsync($"/api/consultations/{consultation.Id}/approve-fee", null), HttpStatusCode.Forbidden, "FORBIDDEN");

        var approved = await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await patient.Client.PostAsync($"/api/consultations/{consultation.Id}/approve-fee", null));
        Assert.Equal("AcceptedAwaitingPayment", approved.Status);
        Assert.NotNull(approved.FeeApprovedAtUtc);
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsync($"/api/consultations/{consultation.Id}/approve-fee", null), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        await ScenarioHelper.AssertErrorAsync(await Checkout(patient.Client, consultation.Id, listedFee), HttpStatusCode.BadRequest, "AMOUNT_MISMATCH");
        Assert.Equal(HttpStatusCode.OK, (await Checkout(patient.Client, consultation.Id, newFee)).StatusCode);

        // Accepting at the requested fee needs no approval and is not an override
        var unchanged = await CreateInstantAsync(patient.Client);
        var unchangedAccepted = await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await Accept(consultant, unchanged.Id, null));
        Assert.Equal("AcceptedAwaitingPayment", unchangedAccepted.Status);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var overrideAudit = await coreDb.AuditLogs.AsNoTracking().SingleAsync(a => a.ActionType == AuditActionType.ConsultationFeeOverride && a.EntityId == consultation.Id.ToString());
        Assert.Equal(ConsultationsDbSeeder.DefaultConsultantUserId, overrideAudit.UserId);
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.ActionType == AuditActionType.ApproveConsultationFee && a.EntityId == consultation.Id.ToString() && a.UserId == patient.UserId));
        Assert.False(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == AuditActionType.ConsultationFeeOverride && a.EntityId == unchanged.Id.ToString()));
    }

    [Fact]
    public async Task CreateConsultation_BoundsDuration_AndTakesPatientOnlyFromToken()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();

        foreach (var hours in new[] { 0, -1, 73 })
            await ScenarioHelper.AssertErrorAsync(await Create(patient.Client, hours), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        foreach (var hours in new[] { 1, 72 })
            Assert.Equal(HttpStatusCode.Created, (await Create(patient.Client, hours)).StatusCode);

        // A body patientId (old field) is ignored: the consultation belongs to the caller
        var spoof = await patient.Client.PostAsJsonAsync("/api/consultations", new
        {
            consultantProfileId = ConsultationsDbSeeder.DefaultConsultantProfileId,
            chiefComplaintAndSymptoms = "Spoof attempt",
            clinicalSummaryConsentGranted = false,
            patientId = CoreDbSeeder.DefaultPatientId
        });
        Assert.Equal(patient.PatientId, (await ReadAsync<ConsultationEndpoints.ConsultationResponse>(spoof, HttpStatusCode.Created)).PatientId);

        // A valid patient session whose token lacks the patient_id claim is rejected
        var noClaimPatient = await s.RegisterPatientAsync();
        string token;
        using (var scope = _factory.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == noClaimPatient.UserId);
            token = scope.ServiceProvider.GetRequiredService<JwtTokenGenerator>().GenerateToken(user);
        }
        var noClaimClient = _factory.CreateClient();
        noClaimClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await ScenarioHelper.AssertErrorAsync(await Create(noClaimClient, 24), HttpStatusCode.BadRequest, "INVALID_PATIENT_IDENTITY");
    }

    [Fact]
    public async Task InstantCancellation_IsRefundableOnlyBeforeConsultantStarts_ThenOnlyConsultantRefunds()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var pharmacist = await s.LoginAsync("pharmacist@erp.local");
        var superAdmin = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();
        var patientPrincipal = ConsultationHubInvoker.Patient(patient.UserId, patient.PatientId);
        var consultantPrincipal = ConsultationHubInvoker.Consultant(ConsultationsDbSeeder.DefaultConsultantUserId);

        // Not started (only the patient wrote): full refund
        var notStarted = await CreatePaidInstantAsync(patient.Client, consultant);
        await ConsultationHubInvoker.SendMessageAsync(_factory.Services, patientPrincipal, notStarted.ChatRoomId, "Hello doctor");
        await Cancel(patient.Client, notStarted.Id);
        await AssertPaymentAsync(notStarted.PaymentId, PaymentStatus.RefundPending);

        // Consultant replied: no automatic refund; the consultant may still issue one
        var replied = await CreatePaidInstantAsync(patient.Client, consultant);
        await ConsultationHubInvoker.SendMessageAsync(_factory.Services, consultantPrincipal, replied.ChatRoomId, "Please describe the pain");
        await ScenarioHelper.AssertErrorAsync(await ConsultantRefund(consultant, replied.PaymentId), HttpStatusCode.Conflict, "INVALID_PAYMENT_STATE");
        await Cancel(patient.Client, replied.Id);
        await AssertPaymentAsync(replied.PaymentId, PaymentStatus.Paid);
        await ScenarioHelper.AssertErrorAsync(await ConsultantRefund(pharmacist, replied.PaymentId), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync(
            $"/api/consultations/payments/{replied.PaymentId}/approve-refund", new RefundEndpoints.ApproveRefundRequest("Self refund"), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await ConsultantRefund(consultant, replied.PaymentId)).StatusCode);
        await AssertPaymentAsync(replied.PaymentId, PaymentStatus.Refunded);

        // A video session also counts as started
        var video = await CreatePaidInstantAsync(patient.Client, consultant);
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{video.Id}/start-video", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{video.Id}/end-video", null)).StatusCode);
        await Cancel(patient.Client, video.Id);
        await AssertPaymentAsync(video.PaymentId, PaymentStatus.Paid);

        // A consultant cancellation is always refundable; SuperAdmin cannot cancel at all
        var byConsultant = await CreatePaidInstantAsync(patient.Client, consultant);
        await ConsultationHubInvoker.SendMessageAsync(_factory.Services, consultantPrincipal, byConsultant.ChatRoomId, "I have to cancel");
        await ScenarioHelper.AssertErrorAsync(await superAdmin.PostAsJsonAsync(
            $"/api/consultations/{byConsultant.Id}/cancel", new ConsultationEndpoints.CancelConsultationRequest("Governance"), TestAuthHelper.JsonOptions),
            HttpStatusCode.Forbidden, "FORBIDDEN");
        await Cancel(consultant, byConsultant.Id);
        await AssertPaymentAsync(byConsultant.PaymentId, PaymentStatus.RefundPending);

        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(a =>
            a.ActionType == AuditActionType.NoRefundCancellation && a.EntityId == replied.PaymentId.ToString()));
    }

    [Fact]
    public async Task EndVideo_IsAllowedOnlyFromInVideoCall()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();

        var pending = await CreateInstantAsync(patient.Client);
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsync($"/api/consultations/{pending.Id}/end-video", null), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        var paid = await CreatePaidInstantAsync(patient.Client, consultant);
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsync($"/api/consultations/{paid.Id}/end-video", null), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsync($"/api/consultations/{paid.Id}/start-video", null)).StatusCode);
        var ended = await ReadAsync<ConsultationEndpoints.EndVideoResponse>(await consultant.PostAsync($"/api/consultations/{paid.Id}/end-video", null));
        Assert.Equal("ActiveChat", ended.Status);
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsync($"/api/consultations/{paid.Id}/end-video", null), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");

        await Cancel(patient.Client, paid.Id);
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsync($"/api/consultations/{paid.Id}/end-video", null), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
    }

    [Fact]
    public async Task Chat_RequiresActiveConsultation_AcceptsOnlyOwnUploads_AndClosesOnCancel()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();
        var principal = ConsultationHubInvoker.Patient(patient.UserId, patient.PatientId);

        var paid = await CreatePaidInstantAsync(patient.Client, consultant);
        var otherPaid = await CreatePaidInstantAsync(patient.Client, consultant);

        await ConsultationHubInvoker.SendMessageAsync(_factory.Services, principal, paid.ChatRoomId, "Text is fine");

        var uploadedUrl = await UploadAsync(patient.Client, paid.Id);
        var otherUploadedUrl = await UploadAsync(patient.Client, otherPaid.Id);
        await ConsultationHubInvoker.SendMessageAsync(_factory.Services, principal, paid.ChatRoomId, null, uploadedUrl);

        foreach (var badUrl in new[]
                 {
                     "https://phishing.example/login.png",
                     otherUploadedUrl,
                     Guid.NewGuid().ToString(),
                     otherUploadedUrl.Split('/')[^1],
                     uploadedUrl,
                     $"/api/consultations/{paid.Id}/attachments/{Guid.NewGuid():N}.png",
                     $"/api/consultations/{paid.Id}/attachments/../{otherPaid.Id:N}/x.png"
                 })
        {
            await Assert.ThrowsAsync<HubException>(() => ConsultationHubInvoker.SendMessageAsync(_factory.Services, principal, paid.ChatRoomId, "see file", badUrl));
        }

        // Status guard holds even if a room was left open
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            await db.Consultations.Where(c => c.Id == otherPaid.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Status, ConsultationStatus.Expired));
        }
        await Assert.ThrowsAsync<HubException>(() => ConsultationHubInvoker.SendMessageAsync(_factory.Services, principal, otherPaid.ChatRoomId, "still there?"));

        await Cancel(consultant, paid.Id);
        var detail = await patient.Client.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{paid.Id}", TestAuthHelper.JsonOptions);
        Assert.True(detail!.IsChatReadOnly);
        await Assert.ThrowsAsync<HubException>(() => ConsultationHubInvoker.SendMessageAsync(_factory.Services, principal, paid.ChatRoomId, "after cancel"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
            var messages = await db.ChatMessages.AsNoTracking().Where(m => m.ChatRoomId == paid.ChatRoomId).ToListAsync();
            Assert.Equal(2, messages.Count);
            Assert.Contains(messages, m => m.AttachmentUrl == uploadedUrl);
        }
    }

    [Fact]
    public async Task ConsultationHoldExpiry_ExpiresRequest_AndNotifiesPatient()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();

        var slotDay = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(12500, 20000));
        var start = new DateTimeOffset(slotDay.Year, slotDay.Month, slotDay.Day, Random.Shared.Next(8, 20), 0, 0, TimeSpan.Zero);
        var slotRes = await consultant.PostAsJsonAsync(
            "/api/consultations/consultants/me/slots", new ConsultantEndpoints.CreateSlotsRequest(start, start.AddMinutes(60), 30), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotRes.StatusCode);
        var slots = (await slotRes.Content.ReadFromJsonAsync<List<ConsultantEndpoints.AvailabilitySlotResponse>>(TestAuthHelper.JsonOptions))!;

        var expiring = await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await patient.Client.PostAsJsonAsync(
            "/api/consultations", new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Knee pain", true, AvailabilitySlotId: slots[0].Id), TestAuthHelper.JsonOptions), HttpStatusCode.Created);
        var live = await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await patient.Client.PostAsJsonAsync(
            "/api/consultations", new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Shoulder pain", true, AvailabilitySlotId: slots[^1].Id), TestAuthHelper.JsonOptions), HttpStatusCode.Created);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        await db.AvailabilitySlots.Where(x => x.Id == slots[0].Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.HeldUntilUtc, DateTimeOffset.UtcNow.AddMinutes(-1)));

        var cleanup = scope.ServiceProvider.GetServices<IHostedService>().OfType<ExpiredSlotCleanupService>().Single();
        Assert.True(await cleanup.ReleaseExpiredHoldsAsync(CancellationToken.None) >= 1);

        Assert.Equal(ConsultationStatus.Expired, (await db.Consultations.AsNoTracking().SingleAsync(c => c.Id == expiring.Id)).Status);
        Assert.Equal(ConsultationStatus.PendingApproval, (await db.Consultations.AsNoTracking().SingleAsync(c => c.Id == live.Id)).Status);

        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var notifications = await coreDb.Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == patient.UserId && n.Type == "CONSULTATION_EXPIRED")
            .Select(n => n.MetadataJson!)
            .ToListAsync();
        Assert.Single(notifications);
        Assert.Contains(expiring.Id.ToString(), notifications[0]);
    }

    [Fact]
    public async Task ConsultantAccept_RequiresActiveAccountAndVerification()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"b3.consultant.{suffix}@erp.local";
        var provision = await sa.PostAsJsonAsync(
            "/api/admin/consultants",
            new AdminConsultantEndpoints.ProvisionConsultantRequest(email, ScenarioHelper.RandomPhone(), "Password123!", $"Batch3 Consultant {suffix}", $"LIC-B3-{suffix}", ConsultationSpecialization.Nutrition, 200m, CommissionPercent: 10m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, provision.StatusCode);
        var profileId = JsonDocument.Parse(await provision.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        var consultant = await s.LoginAsync(email);

        var first = await CreateInstantAsync(patient.Client, profileId);
        var second = await CreateInstantAsync(patient.Client, profileId);

        await SetProfileAsync(profileId, ConsultantAccountStatus.Suspended, VerificationStatus.Approved);
        await ScenarioHelper.AssertErrorAsync(await Accept(consultant, first.Id, null), HttpStatusCode.Forbidden, "CONSULTANT_SUSPENDED");

        await SetProfileAsync(profileId, ConsultantAccountStatus.Active, VerificationStatus.Rejected);
        await ScenarioHelper.AssertErrorAsync(await Accept(consultant, first.Id, null), HttpStatusCode.Forbidden, "CONSULTANT_NOT_VERIFIED");

        await SetProfileAsync(profileId, ConsultantAccountStatus.Active, VerificationStatus.Approved);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, first.Id, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Accept(consultant, second.Id, null)).StatusCode);
    }

    private sealed record PaidConsultation(Guid Id, Guid PaymentId, Guid ChatRoomId);

    private async Task SetProfileAsync(Guid profileId, ConsultantAccountStatus accountStatus, VerificationStatus verification)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        await db.ConsultantProfiles.Where(p => p.Id == profileId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.AccountStatus, accountStatus)
                .SetProperty(p => p.VerificationStatus, verification));
    }

    private static Task<HttpResponseMessage> Create(HttpClient client, int durationHours)
        => client.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Recurring dizziness", true, DurationHours: durationHours),
            TestAuthHelper.JsonOptions);

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreateInstantAsync(HttpClient patientClient, Guid? profileId = null)
    {
        var res = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(profileId ?? ConsultationsDbSeeder.DefaultConsultantProfileId, "Recurring dizziness", true),
            TestAuthHelper.JsonOptions);
        return await ReadAsync<ConsultationEndpoints.ConsultationResponse>(res, HttpStatusCode.Created);
    }

    private static async Task<PaidConsultation> CreatePaidInstantAsync(HttpClient patientClient, HttpClient consultantClient)
    {
        var consultation = await CreateInstantAsync(patientClient);
        await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await Accept(consultantClient, consultation.Id, null));
        var paid = await ReadAsync<PaymentEndpoints.PaymentCheckoutResponse>(await Checkout(patientClient, consultation.Id, consultation.AgreedFeeAmount));
        var detail = await patientClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>($"/api/consultations/{consultation.Id}", TestAuthHelper.JsonOptions);
        Assert.Equal("ActiveChat", detail!.Consultation.Status);
        return new PaidConsultation(consultation.Id, paid.PaymentId, detail.ChatRoomId!.Value);
    }

    private static Task<HttpResponseMessage> Accept(HttpClient consultant, Guid consultationId, decimal? fee)
        => consultant.PostAsJsonAsync($"/api/consultations/{consultationId}/accept", new ConsultationEndpoints.AcceptConsultationRequest(fee), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> Checkout(HttpClient patientClient, Guid consultationId, decimal amount)
        => patientClient.PostAsJsonAsync("/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(consultationId, amount), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> ConsultantRefund(HttpClient client, Guid paymentId)
        => client.PostAsJsonAsync($"/api/consultations/payments/{paymentId}/approve-refund", new RefundEndpoints.ApproveRefundRequest("Goodwill refund"), TestAuthHelper.JsonOptions);

    private static async Task Cancel(HttpClient client, Guid consultationId)
    {
        var res = await client.PostAsJsonAsync($"/api/consultations/{consultationId}/cancel", new ConsultationEndpoints.CancelConsultationRequest("No longer needed"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    private async Task<string> UploadAsync(HttpClient client, Guid consultationId)
        => (await MediaTestHelper.UploadAndConfirmAsync(_factory, client, consultationId, "scan.png", "image/png", MediaTestHelper.Png(8, 8))).AttachmentUrl;

    private async Task AssertPaymentAsync(Guid paymentId, PaymentStatus expected)
    {
        using var scope = _factory.Services.CreateScope();
        var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.Equal(expected, (await coreDb.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId)).Status);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.Equal(expected, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(TestAuthHelper.JsonOptions))!;
    }
}
