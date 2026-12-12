using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class HospitalBookingsTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public HospitalBookingsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task OnlineBooking_WalkInPriority_ReceptionPermissions_Swap_VisitPrint_And_Analytics_WorkEndToEnd()
    {
        var rootClient = _factory.CreateClient();

        var adminLogin = await TestAuthHelper.LoginAsync(rootClient, "admin@erp.local", "Password123!");
        var receptionLogin = await TestAuthHelper.LoginAsync(rootClient, "reception@erp.local", "Password123!");
        var doctorLogin = await TestAuthHelper.LoginAsync(rootClient, "doctor@erp.local", "Password123!");
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");

        var adminClient = TestAuthHelper.CreateAuthenticatedClient(_factory, adminLogin.AccessToken);
        var receptionClient = TestAuthHelper.CreateAuthenticatedClient(_factory, receptionLogin.AccessToken);
        var doctorClient = TestAuthHelper.CreateAuthenticatedClient(_factory, doctorLogin.AccessToken);
        var patientClient = TestAuthHelper.CreateAuthenticatedClient(_factory, patientLogin.AccessToken);

        // Create a dedicated hospital center with AllowReceptionRescheduleOrSwap = false
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var hospitalRes = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/hospitals",
            new CreateHospitalCenterRequest(
                Name: $"Cairo Medical Center {suffix}",
                CenterType: HospitalCenterType.MedicalCenter,
                Address: "10 Nile Corniche, Cairo",
                Phone: "+20225550199",
                AllowReceptionRescheduleOrSwap: false),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, hospitalRes.StatusCode);
        var hospital = await hospitalRes.Content.ReadFromJsonAsync<HospitalCenterResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(hospital);

        var deptRes = await adminClient.PostAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{hospital.Id}/departments",
            new CreateDepartmentRequest("Cardiology", "Cardiology", "Room 12"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, deptRes.StatusCode);
        var department = await deptRes.Content.ReadFromJsonAsync<DepartmentResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(department);

        // Pick a guaranteed collision-free 90-minute future UTC window for this doctor
        DateTimeOffset slotBaseStart;
        using (var scope = _factory.Services.CreateScope())
        {
            var hospitalDb = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            while (true)
            {
                var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(Random.Shared.Next(3700, 9000));
                var startHour = Random.Shared.Next(8, 20);
                var candidate = new DateTimeOffset(day.Year, day.Month, day.Day, startHour, 0, 0, TimeSpan.Zero);
                var candidateEnd = candidate.AddMinutes(90);

                var overlaps = await hospitalDb.ScheduleSlots
                    .AsNoTracking()
                    .AnyAsync(s => s.DoctorUserId == CoreDbSeeder.DefaultHospitalDoctorUserId
                                   && !s.IsDeleted
                                   && s.StartAtUtc < candidateEnd
                                   && s.EndAtUtc > candidate);
                if (!overlaps)
                {
                    slotBaseStart = candidate;
                    break;
                }
            }
        }

        var slotsRes = await adminClient.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(
                HospitalCenterId: hospital.Id,
                DepartmentId: department.Id,
                DoctorUserId: CoreDbSeeder.DefaultHospitalDoctorUserId,
                DoctorName: "Dr. Tarek Mansour, MD",
                Specialty: "Cardiology",
                StartAtUtc: slotBaseStart,
                EndAtUtc: slotBaseStart.AddMinutes(90),
                ConsultationFee: 250.00m,
                SlotDurationMinutes: 30),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, slotsRes.StatusCode);
        var slots = await slotsRes.Content.ReadFromJsonAsync<List<ScheduleSlotResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(slots);
        Assert.Equal(3, slots.Count);

        var slot1100 = slots[0];
        var slot1130 = slots[1];
        var slot1200 = slots[2];

        // 1. Online booking pays immediately and secures the 11:00 slot
        var onlineBookRes = await patientClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/online",
            new CreateOnlineBookingRequest(slot1100.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, onlineBookRes.StatusCode);
        var onlineBooking = await onlineBookRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(onlineBooking);
        Assert.Equal("Online", onlineBooking.BookingType);
        Assert.Equal("Paid", onlineBooking.PaymentStatus);
        Assert.Equal("OnlineGateway", onlineBooking.PaymentMethod);
        Assert.Equal("Confirmed", onlineBooking.Status);

        // 2. Register second patient and test walk-in priority protection
        var (walkInPatientId, walkInPatientClient) = await RegisterSecondPatientAsync(rootClient);

        // Walk-in attempting to displace the confirmed/paid 11:00 online slot must be rejected
        var displaceRes = await receptionClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(
                PatientId: walkInPatientId,
                PaymentMethod: BookingPaymentMethod.Cash,
                ScheduleSlotId: slot1100.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, displaceRes.StatusCode);
        var displaceErr = await displaceRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(displaceErr);
        Assert.Equal("ONLINE_PAID_SLOT_PROTECTED", displaceErr.Code);

        // Walk-in overlapping 11:00-11:30 at 10:45-11:15 is also rejected
        var overlapWalkInRes = await receptionClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(
                PatientId: walkInPatientId,
                PaymentMethod: BookingPaymentMethod.Card,
                HospitalCenterId: hospital.Id,
                DepartmentId: department.Id,
                DoctorUserId: CoreDbSeeder.DefaultHospitalDoctorUserId,
                DoctorName: "Dr. Tarek Mansour, MD",
                Specialty: "Cardiology",
                ScheduledStartUtc: slotBaseStart.AddMinutes(-15),
                ScheduledEndUtc: slotBaseStart.AddMinutes(15),
                Fee: 250.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, overlapWalkInRes.StatusCode);

        // Walk-in booking into open 10:45-11:00 window (before 11:00) with Cash payment succeeds without displacing 11:00
        var earlyWalkInRes = await receptionClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(
                PatientId: walkInPatientId,
                PaymentMethod: BookingPaymentMethod.Cash,
                HospitalCenterId: hospital.Id,
                DepartmentId: department.Id,
                DoctorUserId: CoreDbSeeder.DefaultHospitalDoctorUserId,
                DoctorName: "Dr. Tarek Mansour, MD",
                Specialty: "Cardiology",
                ScheduledStartUtc: slotBaseStart.AddMinutes(-15),
                ScheduledEndUtc: slotBaseStart,
                Fee: 250.00m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, earlyWalkInRes.StatusCode);
        var earlyWalkIn = await earlyWalkInRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(earlyWalkIn);
        Assert.Equal("WalkIn", earlyWalkIn.BookingType);
        Assert.Equal("Cash", earlyWalkIn.PaymentMethod);
        Assert.Equal("Paid", earlyWalkIn.PaymentStatus);

        // Walk-in booking onto 11:30 slot with POS payment succeeds
        var posWalkInRes = await receptionClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(
                PatientId: walkInPatientId,
                PaymentMethod: BookingPaymentMethod.POS,
                ScheduleSlotId: slot1130.Id),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, posWalkInRes.StatusCode);
        var posWalkIn = await posWalkInRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(posWalkIn);
        Assert.Equal("POS", posWalkIn.PaymentMethod);

        // 3. Reception permission guard (blocked when AllowReceptionRescheduleOrSwap = false)
        var blockedRescheduleRes = await receptionClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{posWalkIn.Id}/reschedule",
            new RescheduleBookingRequest(slot1200.Id, "Patient requested later slot"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, blockedRescheduleRes.StatusCode);
        var permErr = await blockedRescheduleRes.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(permErr);
        Assert.Equal("RECEPTION_PERMISSION_DENIED", permErr.Code);

        // Admin enables reception reschedule/swap permission
        var enablePermRes = await adminClient.PutAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{hospital.Id}/settings",
            new UpdateHospitalSettingsRequest(AllowReceptionRescheduleOrSwap: true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, enablePermRes.StatusCode);

        // Reception swaps onlineBooking (11:00) and posWalkIn (11:30)
        var swapRes = await receptionClient.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/swap",
            new SwapBookingsRequest(onlineBooking.Id, posWalkIn.Id, "Doctor requested urgent ordering adjustment"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, swapRes.StatusCode);
        var swappedList = await swapRes.Content.ReadFromJsonAsync<List<BookingResponse>>(TestAuthHelper.JsonOptions);
        Assert.NotNull(swappedList);
        Assert.Equal(slot1130.Id, swappedList[0].ScheduleSlotId);
        Assert.Equal(slot1100.Id, swappedList[1].ScheduleSlotId);

        // Verify both affected patients received unified swap notifications
        var patientNotifRes = await patientClient.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>(
            "/api/core/notifications?pageNumber=1&pageSize=20",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(patientNotifRes);
        Assert.Contains(
            patientNotifRes.Items,
            n => n.Type == "BOOKINGS_SWAPPED"
                 && n.MetadataJson != null
                 && n.MetadataJson.Contains(onlineBooking.Id.ToString(), StringComparison.OrdinalIgnoreCase));

        var walkInNotifRes = await walkInPatientClient.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>(
            "/api/core/notifications?pageNumber=1&pageSize=20",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(walkInNotifRes);
        Assert.Contains(
            walkInNotifRes.Items,
            n => n.Type == "BOOKINGS_SWAPPED"
                 && n.MetadataJson != null
                 && n.MetadataJson.Contains(posWalkIn.Id.ToString(), StringComparison.OrdinalIgnoreCase));

        // Reception reschedules posWalkIn to 12:00 slot (releasing 11:00)
        var rescheduleRes = await receptionClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{posWalkIn.Id}/reschedule",
            new RescheduleBookingRequest(slot1200.Id, "Moved to 12:00"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, rescheduleRes.StatusCode);
        var rescheduled = await rescheduleRes.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(rescheduled);
        Assert.Equal(slot1200.Id, rescheduled.ScheduleSlotId);

        // Cancel earlyWalkIn and check-in onlineBooking
        var cancelRes = await receptionClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{earlyWalkIn.Id}/cancel",
            new CancelBookingRequest("Patient left early"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, cancelRes.StatusCode);

        var checkInRes = await receptionClient.PostAsync(
            $"/api/hospital-bookings/bookings/{onlineBooking.Id}/check-in", null);
        Assert.Equal(HttpStatusCode.OK, checkInRes.StatusCode);

        // 4. Doctor completes clinical visit, manages prescription items, and verifies print + patient summary
        var completeVisitRes = await doctorClient.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{onlineBooking.Id}/visit",
            new CompleteVisitRequest(
                Diagnosis: "Essential Hypertension",
                ChiefComplaint: "Elevated morning blood pressure",
                ClinicalNotes: "Monitor BP daily and reduce sodium intake.",
                VitalsJson: "{\"bp\":\"145/92\",\"hr\":78}",
                GeneralInstructions: "Return for follow-up in 2 weeks.",
                PrescriptionItems:
                [
                    new PrescriptionItemInput("Bisoprolol 5mg", "1 tablet", "Once daily", "30 days", "Morning")
                ]),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, completeVisitRes.StatusCode);
        var visit = await completeVisitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(visit);
        Assert.True(visit.IsCompleted);
        Assert.NotNull(visit.Prescription);
        Assert.Single(visit.Prescription.Items);

        // Add second prescription item, update first item, then remove second item
        var addItemRes = await doctorClient.PostAsJsonAsync(
            $"/api/hospital-bookings/visits/{visit.Id}/prescription/items",
            new PrescriptionItemInput("Aspirin 81mg", "1 tablet", "Once daily", "30 days", "After lunch"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, addItemRes.StatusCode);
        var updatedRx = await addItemRes.Content.ReadFromJsonAsync<VisitPrescriptionDto>(TestAuthHelper.JsonOptions);
        Assert.NotNull(updatedRx);
        Assert.Equal(2, updatedRx.Items.Count);

        var firstItem = updatedRx.Items[0];
        var secondItem = updatedRx.Items[1];

        var editItemRes = await doctorClient.PutAsJsonAsync(
            $"/api/hospital-bookings/visits/{visit.Id}/prescription/items/{firstItem.Id}",
            new PrescriptionItemInput("Bisoprolol 2.5mg", "1 tablet", "Once daily", "30 days", "Morning"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, editItemRes.StatusCode);

        var deleteItemRes = await doctorClient.DeleteAsync(
            $"/api/hospital-bookings/visits/{visit.Id}/prescription/items/{secondItem.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteItemRes.StatusCode);
        var finalRx = await deleteItemRes.Content.ReadFromJsonAsync<VisitPrescriptionDto>(TestAuthHelper.JsonOptions);
        Assert.NotNull(finalRx);
        Assert.Single(finalRx.Items);
        Assert.Equal("Bisoprolol 2.5mg", finalRx.Items[0].MedicationName);

        // Print-ready output
        var printRes = await patientClient.GetFromJsonAsync<VisitPrintResponse>(
            $"/api/hospital-bookings/visits/{visit.Id}/print",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(printRes);
        Assert.Equal(hospital.Name, printRes.HospitalName);
        Assert.Equal("Dr. Tarek Mansour, MD", printRes.DoctorName);
        Assert.Equal("Ahmed Mahmoud", printRes.PatientName);
        Assert.Equal("Essential Hypertension", printRes.Diagnosis);
        Assert.Single(printRes.PrescriptionItems);

        // Patient visit summary & Core clinical summary integration
        var myVisits = await patientClient.GetFromJsonAsync<PagedResult<HospitalVisitSummaryResponse>>(
            "/api/hospital-bookings/patients/me/visits?pageNumber=1&pageSize=10",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(myVisits);
        Assert.Contains(myVisits.Items, v => v.VisitId == visit.Id && v.HospitalName == hospital.Name && v.Diagnosis == "Essential Hypertension");

        var coreSummary = await patientClient.GetFromJsonAsync<PatientEndpoints.PatientClinicalSummaryDetailResponse>(
            "/api/core/patients/me/clinical-summary",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(coreSummary);
        Assert.Contains("Essential Hypertension", coreSummary.ClinicalSummary.ActiveMedicationsJson);

        // 5. Filtered visit report & de-identified scientific research analytics
        var reportRes = await adminClient.GetFromJsonAsync<PagedResult<VisitReportItemResponse>>(
            $"/api/hospital-bookings/reports/visits?hospitalCenterId={hospital.Id}&specialty=Cardiology&bookingType=Online&pageNumber=1&pageSize=10",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(reportRes);
        Assert.Single(reportRes.Items);
        Assert.Equal(visit.Id, reportRes.Items[0].VisitId);
        Assert.Null(reportRes.Items[0].Diagnosis);

        var doctorReportRes = await doctorClient.GetFromJsonAsync<PagedResult<VisitReportItemResponse>>(
            $"/api/hospital-bookings/reports/visits?hospitalCenterId={hospital.Id}&specialty=Cardiology&bookingType=Online&pageNumber=1&pageSize=10",
            TestAuthHelper.JsonOptions);
        Assert.NotNull(doctorReportRes);
        Assert.Equal("Essential Hypertension", Assert.Single(doctorReportRes.Items).Diagnosis);

        var analyticsHttpRes = await doctorClient.GetAsync(
            $"/api/hospital-bookings/analytics/research?{ScenarioHelper.ResearchRange(slotBaseStart)}");
        Assert.Equal(HttpStatusCode.OK, analyticsHttpRes.StatusCode);
        var rawAnalyticsJson = await analyticsHttpRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Ahmed Mahmoud", rawAnalyticsJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("patient@erp.local", rawAnalyticsJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("29001011234567", rawAnalyticsJson, StringComparison.OrdinalIgnoreCase);

        var analytics = await analyticsHttpRes.Content.ReadFromJsonAsync<ResearchAnalyticsResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(analytics);
        // Fewer than five patients: every count is suppressed and the free-text diagnosis never appears.
        Assert.DoesNotContain("Essential Hypertension", rawAnalyticsJson, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ResearchAnalytics.MinimumGroupSize, analytics.MinimumGroupSize);
        Assert.Null(analytics.TotalBookings);
        Assert.Null(analytics.CompletedVisitsCount);
        Assert.Empty(analytics.BySpecialty);
        Assert.Empty(analytics.ByDiagnosis);
    }

    private async Task<(Guid PatientId, HttpClient Client)> RegisterSecondPatientAsync(HttpClient rootClient)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var payload = $$"""
        {
          "email": "walkin.patient.{{suffix}}@erp.local",
          "phoneNumber": "+2010{{Random.Shared.Next(10000000, 99999999)}}",
          "password": "Password123!",
          "fullName": "WalkIn Patient {{suffix}}",
          "nationalId": "29{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "1993-04-10",
          "gender": "Male",
          "bloodType": "OPositive",
          "weightKg": 78.0,
          "heightCm": 175.0
        }
        """;

        var res = await rootClient.PostAsync(
            "/api/core/auth/register-patient",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();

        var reg = await res.Content.ReadFromJsonAsync<AuthEndpoints.RegisterPatientResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(reg);
        return (reg.PatientId, TestAuthHelper.CreateAuthenticatedClient(_factory, reg.Token));
    }
}
