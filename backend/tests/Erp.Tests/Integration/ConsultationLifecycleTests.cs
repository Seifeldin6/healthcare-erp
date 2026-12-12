using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Endpoints;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class ConsultationLifecycleTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ConsultationLifecycleTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task FullConsultationLifecycle_StateMachine_ExecutesCorrectly()
    {
        var rootClient = _factory.CreateClient();

        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "consultant@erp.local", "Password123!");

        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.Token);
        var consultantClient = TestAuthHelper.CreateAuthenticatedClient(_factory, consultantLogin.Token);

        var consultantProfileId = ConsultationsDbSeeder.DefaultConsultantProfileId;

        var createRequest = new ConsultationEndpoints.CreateConsultationRequest(
            ConsultantProfileId: consultantProfileId,
            ChiefComplaintAndSymptoms: "Severe migraine attacks and sleep disturbances for the past 2 weeks.",
            ClinicalSummaryConsentGranted: true,
            DurationHours: 24);

        var createRes = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            createRequest,
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);

        var created = await createRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal("Pending", created.Status);
        Assert.Equal(150.00m, created.AgreedFeeAmount);

        var consultationId = created.Id;

        var prematurePayRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultationId, 150.00m),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, prematurePayRes.StatusCode);
        var prematureErr = await prematurePayRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(prematureErr);
        Assert.Contains("AcceptedAwaitingPayment", prematureErr.Message);

        var acceptRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultationId}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(Fee: 150.00m),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, acceptRes.StatusCode);
        var accepted = await acceptRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(accepted);
        Assert.Equal("AcceptedAwaitingPayment", accepted.Status);
        Assert.Equal(150.00m, accepted.AgreedFeeAmount);
        Assert.NotNull(accepted.AcceptedAtUtc);

        var payRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultationId, 150.00m),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, payRes.StatusCode);
        var payResult = await payRes.Content.ReadFromJsonAsync<PaymentEndpoints.PaymentCheckoutResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(payResult);
        Assert.NotEqual(Guid.Empty, payResult.PaymentId);
        Assert.Equal("Paid", payResult.Status);

        var detailRes = await patientClient.GetAsync($"/api/consultations/{consultationId}");
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detail = await detailRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal("ActiveChat", detail.Consultation.Status);
        Assert.Equal("Ahmed Mahmoud", detail.Consultation.PatientName);
        Assert.Equal("Dr. Laila Farouk", detail.Consultation.ConsultantName);
        Assert.Equal("HerbalAndComplementaryMedicine", detail.Consultation.ConsultantSpecialization);
        Assert.NotNull(detail.ChatRoomId);
        Assert.Equal(detail.ChatRoomId, detail.Consultation.ChatRoomId);
        Assert.NotNull(detail.ChatRoom);
        Assert.False(detail.IsChatReadOnly);

        var listRes = await patientClient.GetAsync("/api/consultations?pageNumber=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var list = await listRes.Content.ReadFromJsonAsync<PagedResult<ConsultationEndpoints.ConsultationResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(list);
        var listedItem = Assert.Single(list.Items, x => x.Id == consultationId);
        Assert.Equal("Ahmed Mahmoud", listedItem.PatientName);
        Assert.Equal("Dr. Laila Farouk", listedItem.ConsultantName);
        Assert.Equal("HerbalAndComplementaryMedicine", listedItem.ConsultantSpecialization);
        Assert.Equal(detail.ChatRoomId, listedItem.ChatRoomId);

        var repeatPayRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(consultationId, 150.00m),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, repeatPayRes.StatusCode);

        var startVideoRes = await consultantClient.PostAsync(
            $"/api/consultations/{consultationId}/start-video", null);

        Assert.Equal(HttpStatusCode.OK, startVideoRes.StatusCode);
        var videoPayload = await startVideoRes.Content.ReadFromJsonAsync<ConsultationEndpoints.VideoJoinResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(videoPayload);
        Assert.Equal("Active", videoPayload.Status);
        Assert.Equal(_factory.VideoServerUrl, videoPayload.ServerUrl);
        Assert.StartsWith(_factory.VideoServerUrl, videoPayload.JoinUrl);
        Assert.Contains(videoPayload.RoomName, videoPayload.JoinUrl);
        Assert.False(string.IsNullOrWhiteSpace(videoPayload.Token));

        var inVideoConsultation = await consultantClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(
            $"/api/consultations/{consultationId}", TestAuthHelper.JsonOptions);
        Assert.NotNull(inVideoConsultation);
        Assert.Equal("InVideoCall", inVideoConsultation.Consultation.Status);

        var endVideoRes = await consultantClient.PostAsync(
            $"/api/consultations/{consultationId}/end-video", null);

        Assert.Equal(HttpStatusCode.OK, endVideoRes.StatusCode);
        var endVideoResult = await endVideoRes.Content.ReadFromJsonAsync<ConsultationEndpoints.EndVideoResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(endVideoResult);
        Assert.Equal("ActiveChat", endVideoResult.Status);

        var prescriptionRequest = new ConsultationEndpoints.IssuePrescriptionRequest(
            ClinicalDiagnosisSummary: "Tension cephalalgia with secondary insomnia.",
            Items:
            [
                new ConsultationEndpoints.CreatePrescriptionItemRequest(
                    ItemType: "Herb",
                    HerbId: null,
                    Name: "Matricaria chamomilla (Chamomile)",
                    Dosage: "2g dried flower infusion",
                    Frequency: "Once daily at night",
                    Duration: "14 days",
                    Instructions: "Steep in 200ml boiling water covered for 10 minutes, drink before bedtime")
            ],
            InteractionWarnings: "No significant adverse interaction with patient's Amlodipine regimen.",
            DietaryAndLifestyleInstructions: "Avoid screen exposure 1 hour before sleep and reduce caffeine intake.",
            DurationDays: 14,
            PdfDocumentUrl: "https://storage.greenlife.local/rx/rx-sample-01.pdf");

        // A prescription document must be a file uploaded to this consultation, never an external link
        var externalLinkRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultationId}/prescriptions",
            prescriptionRequest,
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, externalLinkRes.StatusCode);
        Assert.Equal("INVALID_ATTACHMENT", (await externalLinkRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))?.Code);
        prescriptionRequest = prescriptionRequest with { PdfDocumentUrl = null };

        var rxRes = await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultationId}/prescriptions",
            prescriptionRequest,
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, rxRes.StatusCode);
        var rxResult = await rxRes.Content.ReadFromJsonAsync<ConsultationEndpoints.PrescriptionResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(rxResult);
        Assert.Equal("Completed", rxResult.ConsultationStatus);
        Assert.True(rxResult.ChatRoomClosed);
        Assert.StartsWith("RX-", rxResult.PrescriptionNumber);

        var finalConsultation = await patientClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(
            $"/api/consultations/{consultationId}", TestAuthHelper.JsonOptions);
        Assert.NotNull(finalConsultation);
        Assert.Equal("Completed", finalConsultation.Consultation.Status);
        Assert.True(finalConsultation.IsChatReadOnly);
        Assert.NotNull(finalConsultation.Prescription);
        Assert.Equal(rxResult.PrescriptionNumber, finalConsultation.Prescription.PrescriptionNumber);

        var patientSummaryRes = await patientClient.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(
            "/api/core/patients/me/clinical-summary", TestAuthHelper.JsonOptions);
        Assert.NotNull(patientSummaryRes);
        Assert.Contains(rxResult.PrescriptionNumber, patientSummaryRes.ClinicalSummary.ActiveHerbalPrescriptionsJson);
        Assert.Contains("Matricaria chamomilla", patientSummaryRes.ClinicalSummary.ActiveHerbalPrescriptionsJson);
    }
}
