using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.TelePharmacy.Data;
using Erp.Modules.TelePharmacy.Endpoints;
using Erp.Modules.TelePharmacy.Enums;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class ConsultationUpgradeTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ConsultationUpgradeTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MultiSpecialtyDoctor_CalendarSlots_Booking_Attachments_And_UnifiedPrescription_WorkEndToEnd()
    {
        var rootClient = _factory.CreateClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        // 1. Register Doctor consultant and create Orthopedics profile
        var docRegRes = await rootClient.PostAsJsonAsync(
            "/api/core/auth/register-consultant",
            new AuthEndpoints.RegisterConsultantRequest(
                Email: $"dr.ortho.{suffix}@erp.local",
                PhoneNumber: $"+2011{Random.Shared.Next(10000000, 99999999)}",
                Password: "Password123!",
                FullName: $"Dr. Ortho {suffix}",
                Role: "Doctor",
                ConsultantType: "Doctor"),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, docRegRes.StatusCode);
        var docAuth = await docRegRes.Content.ReadFromJsonAsync<AuthEndpoints.RegisterConsultantResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(docAuth);
        Assert.Equal("Doctor", docAuth.Role);

        var docClient = TestAuthHelper.CreateAuthenticatedClient(_factory, docAuth.AccessToken);

        var profileRes = await docClient.PostAsJsonAsync(
            "/api/telepharmacy/consultants/me/profile",
            new PharmacistEndpoints.UpsertPharmacistProfileRequest(
                SyndicateLicenseNumber: $"DOC-ORTHO-{suffix}",
                Specialization: PharmacistSpecialization.Orthopedics,
                Bio: "Orthopedic spine and joint specialist.",
                ConsultationFee: 300.00m,
                ConsultantType: ConsultantType.Doctor),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, profileRes.StatusCode);
        var docProfile = await profileRes.Content.ReadFromJsonAsync<PharmacistEndpoints.PharmacistResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(docProfile);
        Assert.Equal("Doctor", docProfile.ConsultantType);
        Assert.Equal("Orthopedics", docProfile.Specialization);

        // Verify multi-specialty filtering
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        var orthoListRes = await patientClient.GetAsync("/api/telepharmacy/consultants?consultantType=Doctor&specialization=Orthopedics&pageNumber=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, orthoListRes.StatusCode);
        var orthoList = await orthoListRes.Content.ReadFromJsonAsync<PagedResult<PharmacistEndpoints.PharmacistResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(orthoList);
        Assert.Contains(orthoList.Items, p => p.Id == docProfile.Id);
        Assert.DoesNotContain(orthoList.Items, p => p.Id == TelePharmacyDbSeeder.DefaultPharmacistProfileId);

        // 2. Bulk create 4 x 30-minute calendar slots and verify overlap rejection
        var baseStart = DateTimeOffset.UtcNow.AddDays(2);
        baseStart = new DateTimeOffset(baseStart.Year, baseStart.Month, baseStart.Day, 10, 0, 0, TimeSpan.Zero);

        var bulkCreateRes = await docClient.PostAsJsonAsync(
            "/api/telepharmacy/consultants/me/slots",
            new PharmacistEndpoints.CreateSlotsRequest(
                StartAtUtc: baseStart,
                EndAtUtc: baseStart.AddHours(2),
                SlotDurationMinutes: 30),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, bulkCreateRes.StatusCode);
        var createdSlots = await bulkCreateRes.Content.ReadFromJsonAsync<List<PharmacistEndpoints.AvailabilitySlotResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(createdSlots);
        Assert.Equal(4, createdSlots.Count);

        var overlapRes = await docClient.PostAsJsonAsync(
            "/api/telepharmacy/consultants/me/slots",
            new PharmacistEndpoints.CreateSlotsRequest(
                StartAtUtc: baseStart.AddMinutes(15),
                EndAtUtc: baseStart.AddMinutes(45)),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, overlapRes.StatusCode);
        var overlapErr = await overlapRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(overlapErr);
        Assert.Equal("SLOT_OVERLAP", overlapErr.Code);

        // Delete slot 4
        var deleteRes = await docClient.DeleteAsync($"/api/telepharmacy/consultants/me/slots/{createdSlots[3].Id}");
        Assert.Equal(HttpStatusCode.OK, deleteRes.StatusCode);

        var availableRes = await patientClient.GetFromJsonAsync<PagedResult<PharmacistEndpoints.AvailabilitySlotResponse>>(
            $"/api/telepharmacy/consultants/{docProfile.Id}/slots?pageNumber=1&pageSize=20",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(availableRes);
        Assert.Equal(3, availableRes.TotalCount);

        // 3. Calendar booking lifecycle + double-booking prevention + rejection release
        var slot1 = createdSlots[0];
        var slot2 = createdSlots[1];

        var bookRes = await patientClient.PostAsJsonAsync(
            "/api/telepharmacy/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(
                PharmacistProfileId: docProfile.Id,
                ChiefComplaintAndSymptoms: "Lower back pain after sports activity.",
                ClinicalSummaryConsentGranted: true,
                AvailabilitySlotId: slot1.Id),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var bookedConsultation = await bookRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(bookedConsultation);
        Assert.Equal("PendingApproval", bookedConsultation.Status);
        Assert.Equal(slot1.Id, bookedConsultation.AvailabilitySlotId);
        Assert.Equal(slot1.StartAtUtc, bookedConsultation.ScheduledStartUtc);

        // Register second patient who attempts to double-book the same slot1
        var otherPatientClient = await RegisterAndCreatePatientClientAsync(rootClient);
        var doubleBookRes = await otherPatientClient.PostAsJsonAsync(
            "/api/telepharmacy/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(
                PharmacistProfileId: docProfile.Id,
                ChiefComplaintAndSymptoms: "Concurrent booking attempt",
                ClinicalSummaryConsentGranted: true,
                AvailabilitySlotId: slot1.Id),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, doubleBookRes.StatusCode);
        var doubleBookErr = await doubleBookRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(doubleBookErr);
        Assert.Equal("SLOT_UNAVAILABLE", doubleBookErr.Code);

        // Reject flow releases slot2 immediately back to Available
        var bookSlot2Res = await patientClient.PostAsJsonAsync(
            "/api/telepharmacy/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(
                PharmacistProfileId: docProfile.Id,
                ChiefComplaintAndSymptoms: "Follow-up knee stiffness.",
                ClinicalSummaryConsentGranted: true,
                AvailabilitySlotId: slot2.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, bookSlot2Res.StatusCode);
        var slot2Consultation = await bookSlot2Res.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(slot2Consultation);

        var rejectRes = await docClient.PostAsJsonAsync(
            $"/api/telepharmacy/consultations/{slot2Consultation.Id}/reject",
            new ConsultationEndpoints.RejectConsultationRequest("Time conflict in clinic."),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, rejectRes.StatusCode);

        var afterRejectSlots = await patientClient.GetFromJsonAsync<PagedResult<PharmacistEndpoints.AvailabilitySlotResponse>>(
            $"/api/telepharmacy/consultants/{docProfile.Id}/slots?pageNumber=1&pageSize=20",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(afterRejectSlots);
        Assert.Contains(afterRejectSlots.Items, s => s.Id == slot2.Id);
        Assert.DoesNotContain(afterRejectSlots.Items, s => s.Id == slot1.Id);

        // Accept slot1 consultation -> AcceptedAwaitingPayment -> Pay -> Confirmed & Booked
        var acceptRes = await docClient.PostAsJsonAsync(
            $"/api/telepharmacy/consultations/{bookedConsultation.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(Fee: 300.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, acceptRes.StatusCode);
        var accepted = await acceptRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(accepted);
        Assert.Equal("AcceptedAwaitingPayment", accepted.Status);

        var payRes = await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(bookedConsultation.Id, 300.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, payRes.StatusCode);

        var confirmedDetail = await patientClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(
            $"/api/telepharmacy/consultations/{bookedConsultation.Id}",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(confirmedDetail);
        Assert.Equal("Confirmed", confirmedDetail.Consultation.Status);
        Assert.NotNull(confirmedDetail.ChatRoomId);

        // 4. Secure chat attachment upload, validation & IDOR check
        using var badTypeContent = new MultipartFormDataContent();
        var badBytes = new ByteArrayContent(Encoding.UTF8.GetBytes("not an image"));
        badBytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        badTypeContent.Add(badBytes, "file", "malware.exe");

        var badTypeRes = await patientClient.PostAsync(
            $"/api/telepharmacy/consultations/{bookedConsultation.Id}/attachments",
            badTypeContent);
        Assert.Equal(HttpStatusCode.BadRequest, badTypeRes.StatusCode);
        var badTypeErr = await badTypeRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(badTypeErr);
        Assert.Equal("INVALID_FILE_TYPE", badTypeErr.Code);

        var pngHeader = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4 };
        using var validContent = new MultipartFormDataContent();
        var pngBytes = new ByteArrayContent(pngHeader);
        pngBytes.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        validContent.Add(pngBytes, "file", "xray-scan.png");

        var uploadRes = await patientClient.PostAsync(
            $"/api/telepharmacy/consultations/{bookedConsultation.Id}/attachments",
            validContent);
        Assert.Equal(HttpStatusCode.OK, uploadRes.StatusCode);
        var uploaded = await uploadRes.Content.ReadFromJsonAsync<ConsultationEndpoints.AttachmentUploadResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(uploaded);
        Assert.Equal("xray-scan.png", uploaded.FileName);
        Assert.Equal("image/png", uploaded.ContentType);

        // Assigned doctor can download attachment
        var docDownloadRes = await docClient.GetAsync(uploaded.AttachmentUrl);
        Assert.Equal(HttpStatusCode.OK, docDownloadRes.StatusCode);
        Assert.Equal("image/png", docDownloadRes.Content.Headers.ContentType?.MediaType);
        var downloadedBytes = await docDownloadRes.Content.ReadAsByteArrayAsync();
        Assert.Equal(pngHeader, downloadedBytes);

        // Unrelated patient is blocked by IDOR guard (403 FORBIDDEN)
        var idorDownloadRes = await otherPatientClient.GetAsync(uploaded.AttachmentUrl);
        Assert.Equal(HttpStatusCode.Forbidden, idorDownloadRes.StatusCode);

        // 5. Doctor issues unified prescription containing both Medication and Herb items
        var rxRes = await docClient.PostAsJsonAsync(
            $"/api/telepharmacy/consultations/{bookedConsultation.Id}/prescriptions",
            new ConsultationEndpoints.IssuePrescriptionRequest(
                ClinicalDiagnosisSummary: "Acute lumbar strain",
                Items:
                [
                    new ConsultationEndpoints.CreatePrescriptionItemRequest(
                        ItemType: "Medication",
                        HerbId: null,
                        Name: "Ibuprofen 400mg",
                        Dosage: "1 tablet",
                        Frequency: "Twice daily",
                        Duration: "7 days",
                        Instructions: "Take after food"),
                    new ConsultationEndpoints.CreatePrescriptionItemRequest(
                        ItemType: "Herb",
                        HerbId: null,
                        Name: "Matricaria chamomilla",
                        Dosage: "2g infusion",
                        Frequency: "Bedtime",
                        Duration: "14 days",
                        Instructions: "Steep 10 minutes")
                ],
                InteractionWarnings: "Avoid empty stomach.",
                DietaryAndLifestyleInstructions: "Rest and gentle stretching.",
                DurationDays: 14),
            TestAuthHelper.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, rxRes.StatusCode);
        var rx = await rxRes.Content.ReadFromJsonAsync<ConsultationEndpoints.PrescriptionResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(rx);
        Assert.Equal("Completed", rx.ConsultationStatus);
        Assert.True(rx.ChatRoomClosed);
        Assert.Equal(2, rx.Items.Count);
        Assert.Contains(rx.Items, i => i.ItemType == "Medication" && i.Name == "Ibuprofen 400mg");
        Assert.Contains(rx.Items, i => i.ItemType == "Herb" && i.Name == "Matricaria chamomilla");

        // Verify Core PatientClinicalSummary updated with both medications and herbs
        var clinicalSummary = await patientClient.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(
            "/api/core/patients/me/clinical-summary",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(clinicalSummary);
        Assert.Contains("Ibuprofen 400mg", clinicalSummary.ClinicalSummary.ActiveMedicationsJson);
        Assert.Contains("Matricaria chamomilla", clinicalSummary.ClinicalSummary.ActiveHerbalPrescriptionsJson);
    }

    private async Task<HttpClient> RegisterAndCreatePatientClientAsync(HttpClient rootClient)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var payload = $$"""
        {
          "email": "patient.upgrade.{{suffix}}@erp.local",
          "phoneNumber": "+2010{{Random.Shared.Next(10000000, 99999999)}}",
          "password": "Password123!",
          "fullName": "Other Patient {{suffix}}",
          "nationalId": "29{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "1995-03-12",
          "gender": "Female",
          "bloodType": "OPositive",
          "weightKg": 62.0,
          "heightCm": 166.0
        }
        """;

        var res = await rootClient.PostAsync(
            "/api/core/auth/register-patient",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();

        var reg = await res.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(reg);
        return TestAuthHelper.CreateAuthenticatedClient(_factory, reg.Token);
    }
}
