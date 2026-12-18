using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Erp.Api.Sync;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Sync;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Erp.Tests.Integration;

// Offline sync foundation (task 04): change feeds, idempotency keys, the batch endpoint, and client-generated ids.
[Collection("IntegrationTests")]
public class OfflineSyncTests
{
    private const string Feed = "/api/hospital-bookings/sync";
    private readonly ErpTestWebApplicationFactory _factory;

    public OfflineSyncTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task BookingAndSlotFeeds_ReturnChangesSinceCursor_WithTombstones_ServerTimestamps_AndTenantScope()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var b = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(a.TenantAdmin.Client, a, a.Doctor.UserId, 2);
        var otherDoctorSlots = await ScenarioHelper.CreateSlotsAsync(a.TenantAdmin.Client, a, a.SecondDoctor.UserId, 1);

        var clientId = Guid.NewGuid();
        var booking = await CreateWalkInAsync(a.Reception.Client, patient.PatientId, slots[0].Id, clientId);
        Assert.Equal(clientId, booking.Id);
        var otherDoctorBooking = await CreateWalkInAsync(a.Reception.Client, patient.PatientId, otherDoctorSlots[0].Id, Guid.NewGuid());

        var (initial, cursor) = await DrainAsync<BookingSyncDto>(a.Reception.Client, $"{Feed}/bookings", null, all => all.Any(c => c.Id == clientId));
        var created = Assert.Single(initial, c => c.Id == clientId);
        Assert.Equal(SyncOperation.Upsert, created.Operation);
        Assert.Equal("Confirmed", created.Data!.Status);
        Assert.NotNull(created.Data.PatientName);
        Assert.Null(created.Data.PatientNotes);
        Assert.True(created.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(-5));

        var (nothingNew, _) = await DrainAsync<BookingSyncDto>(a.Reception.Client, $"{Feed}/bookings", cursor);
        Assert.DoesNotContain(nothingNew, c => c.Id == clientId);

        // CheckIn() does not set UpdatedAt itself; the database stamps the server time on the change.
        Assert.Equal(HttpStatusCode.OK, (await a.Reception.Client.PostAsync($"/api/hospital-bookings/bookings/{clientId}/check-in", null)).StatusCode);
        var (afterCheckIn, _) = await DrainAsync<BookingSyncDto>(a.Reception.Client, $"{Feed}/bookings", cursor, all => all.Any(c => c.Id == clientId));
        var checkedIn = Assert.Single(afterCheckIn, c => c.Id == clientId);
        Assert.Equal("CheckedIn", checkedIn.Data!.Status);
        Assert.True(checkedIn.UpdatedAt > created.UpdatedAt);

        // A doctor's feed carries only their own bookings; another tenant never sees them.
        var (doctorFeed, _) = await DrainAsync<BookingSyncDto>(a.Doctor.Client, $"{Feed}/bookings", null, all => all.Any(c => c.Id == clientId));
        Assert.Contains(doctorFeed, c => c.Id == clientId);
        Assert.DoesNotContain(doctorFeed, c => c.Id == otherDoctorBooking.Id);
        var (otherTenantFeed, _) = await DrainAsync<BookingSyncDto>(b.Reception.Client, $"{Feed}/bookings", null);
        Assert.DoesNotContain(otherTenantFeed, c => c.Id == clientId || c.Id == otherDoctorBooking.Id);

        // A soft-deleted slot comes back as a tombstone without its content.
        var (slotFeed, slotCursor) = await DrainAsync<ScheduleSlotSyncDto>(a.TenantAdmin.Client, $"{Feed}/schedule-slots?hospitalCenterId={a.CenterId}", null, all => all.Any(c => c.Id == slots[1].Id));
        Assert.Contains(slotFeed, c => c.Id == slots[1].Id && c.Operation == SyncOperation.Upsert);
        Assert.Equal(HttpStatusCode.OK, (await a.TenantAdmin.Client.DeleteAsync($"/api/hospital-bookings/schedules/slots/{slots[1].Id}")).StatusCode);
        var (afterDelete, _) = await DrainAsync<ScheduleSlotSyncDto>(a.TenantAdmin.Client, $"{Feed}/schedule-slots?hospitalCenterId={a.CenterId}", slotCursor, all => all.Any(c => c.Id == slots[1].Id));
        var tombstone = Assert.Single(afterDelete, c => c.Id == slots[1].Id);
        Assert.Equal(SyncOperation.Delete, tombstone.Operation);
        Assert.Null(tombstone.Data);
        Assert.NotNull(tombstone.DeletedAt);

        // Paging: with limit 1 the first page reports that more changes follow.
        var firstPage = await GetPageAsync<BookingSyncDto>(a.Reception.Client, $"{Feed}/bookings?limit=1", null);
        Assert.Single(firstPage.Changes);
        Assert.True(firstPage.HasMore);
    }

    [Fact]
    public async Task Feeds_EnforceRolesScopeAndCursorBinding()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var b = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");

        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Feed}/bookings"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.GetAsync($"{Feed}/bookings"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Feed}/hospital-centers"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.GetAsync($"{Feed}/bookings?hospitalCenterId={b.CenterId}"), HttpStatusCode.NotFound, "HOSPITAL_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.GetAsync($"{Feed}/bookings?limit=0"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.GetAsync($"{Feed}/bookings?cursor=not-a-cursor"), HttpStatusCode.BadRequest, "SYNC_CURSOR_INVALID");

        // A cursor is bound to its caller, collection and scope.
        var page = await GetPageAsync<BookingSyncDto>(a.Reception.Client, $"{Feed}/bookings", null);
        await ScenarioHelper.AssertErrorAsync(await a.Doctor.Client.GetAsync($"{Feed}/bookings?cursor={page.NextCursor}"), HttpStatusCode.BadRequest, "SYNC_CURSOR_INVALID");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.GetAsync($"{Feed}/schedule-slots?cursor={page.NextCursor}"), HttpStatusCode.BadRequest, "SYNC_CURSOR_INVALID");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.GetAsync($"{Feed}/bookings?hospitalCenterId={a.CenterId}&cursor={page.NextCursor}"), HttpStatusCode.BadRequest, "SYNC_CURSOR_INVALID");

        var (centers, _) = await DrainAsync<HospitalCenterSyncDto>(a.Nurse.Client, $"{Feed}/hospital-centers", null, all => all.Any(c => c.Id == a.CenterId));
        Assert.Contains(centers, c => c.Id == a.CenterId);
        Assert.DoesNotContain(centers, c => c.Id == b.CenterId);
        Assert.All(centers, c => Assert.Equal(a.TenantId, c.Data!.TenantId));
    }

    [Fact]
    public async Task ClinicalFeeds_RequireCareRelationship_AreAudited_AndPrescriptionItemChangesMoveTheFeed()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var b = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        var slots = await ScenarioHelper.CreateSlotsAsync(a.TenantAdmin.Client, a, a.Doctor.UserId, 1);
        var booking = await CreateWalkInAsync(a.Reception.Client, patient.PatientId, slots[0].Id, Guid.NewGuid());

        var visitId = Guid.NewGuid();
        var firstItemId = Guid.NewGuid();
        var secondItemId = Guid.NewGuid();
        var visitRes = await a.Doctor.Client.PostAsJsonAsync($"/api/hospital-bookings/bookings/{booking.Id}/visit", new CompleteVisitRequest(
            "Acute bronchitis",
            PrescriptionItems:
            [
                new PrescriptionItemInput("Amoxicillin", "500 mg", Id: firstItemId),
                new PrescriptionItemInput("Paracetamol", "1 g", Id: secondItemId)
            ],
            DiagnosisCode: "J20.9",
            VisitId: visitId), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, visitRes.StatusCode);
        var visit = (await visitRes.Content.ReadFromJsonAsync<ClinicalVisitResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(visitId, visit.Id);
        Assert.Contains(visit.Prescription!.Items, i => i.Id == firstItemId);

        var visitsUrl = $"{Feed}/patients/{patient.PatientId}/clinical-visits";
        var prescriptionsUrl = $"{Feed}/patients/{patient.PatientId}/visit-prescriptions";

        var (visits, _) = await DrainAsync<ClinicalVisitSyncDto>(a.Doctor.Client, visitsUrl, null, all => all.Any(c => c.Id == visitId));
        var syncedVisit = Assert.Single(visits, c => c.Id == visitId);
        Assert.Equal("J20.9", syncedVisit.Data!.DiagnosisCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.True(await coreDb.AuditLogs.AsNoTracking().AnyAsync(l =>
                l.UserId == a.Doctor.UserId &&
                l.EntityId == patient.PatientId.ToString() &&
                l.ActionType == AuditActionType.SyncClinicalHistory));
        }

        var (prescriptions, rxCursor) = await DrainAsync<VisitPrescriptionSyncDto>(a.Doctor.Client, prescriptionsUrl, null, all => all.Any(c => c.Data?.ClinicalVisitId == visitId));
        var prescription = Assert.Single(prescriptions, c => c.Data?.ClinicalVisitId == visitId);
        Assert.Equal(2, prescription.Data!.Items.Count);

        // Removing an item changes the prescription in the feed, with the item no longer listed.
        Assert.Equal(HttpStatusCode.OK, (await a.Doctor.Client.DeleteAsync($"/api/hospital-bookings/visits/{visitId}/prescription/items/{secondItemId}")).StatusCode);
        var (changed, _) = await DrainAsync<VisitPrescriptionSyncDto>(a.Doctor.Client, prescriptionsUrl, rxCursor, all => all.Any(c => c.Id == prescription.Id));
        var updated = Assert.Single(changed, c => c.Id == prescription.Id);
        Assert.Equal(firstItemId, Assert.Single(updated.Data!.Items).Id);

        // No care relationship, wrong role, another tenant, or SuperAdmin: no clinical feed.
        await ScenarioHelper.AssertErrorAsync(await a.SecondDoctor.Client.GetAsync(visitsUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await a.Nurse.Client.GetAsync(visitsUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.GetAsync(visitsUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await a.TenantAdmin.Client.GetAsync(prescriptionsUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await b.Doctor.Client.GetAsync(visitsUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync(prescriptionsUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.GetAsync(visitsUrl), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task ChangeFeed_NeverSkipsATransactionThatCommitsLate()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var secondDepartmentRes = await a.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/hospitals/{a.CenterId}/departments",
            new CreateDepartmentRequest("Pediatrics", "Pediatrics", "Room 9"),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, secondDepartmentRes.StatusCode);
        var secondDepartment = (await secondDepartmentRes.Content.ReadFromJsonAsync<DepartmentResponse>(TestAuthHelper.JsonOptions))!;

        var url = $"{Feed}/departments?hospitalCenterId={a.CenterId}";
        var (_, cursor) = await DrainAsync<DepartmentSyncDto>(a.Reception.Client, url, null, all => all.Any(c => c.Id == secondDepartment.Id));

        await using var slow = new NpgsqlConnection(_factory.ConnectionString);
        await slow.OpenAsync();
        await using var slowTx = await slow.BeginTransactionAsync();
        await using (var update = new NpgsqlCommand("UPDATE hospital_bookings.departments SET \"RoomNumber\" = 'Late' WHERE \"Id\" = @id", slow, slowTx))
        {
            update.Parameters.AddWithValue("id", a.DepartmentId);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        }

        await using (var fast = new NpgsqlConnection(_factory.ConnectionString))
        {
            await fast.OpenAsync();
            await using var update = new NpgsqlCommand("UPDATE hospital_bookings.departments SET \"RoomNumber\" = 'Early' WHERE \"Id\" = @id", fast);
            update.Parameters.AddWithValue("id", secondDepartment.Id);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        }

        // The later transaction already committed, but it is held back while the earlier one is still open.
        var whileOpen = await GetPageAsync<DepartmentSyncDto>(a.Reception.Client, url, cursor);
        Assert.Empty(whileOpen.Changes);
        Assert.Equal(cursor, whileOpen.NextCursor);

        await slowTx.CommitAsync();

        var (afterCommit, _) = await DrainAsync<DepartmentSyncDto>(a.Reception.Client, url, cursor,
            all => all.Any(c => c.Id == a.DepartmentId) && all.Any(c => c.Id == secondDepartment.Id));
        var late = afterCommit.FindIndex(c => c.Id == a.DepartmentId);
        var early = afterCommit.FindIndex(c => c.Id == secondDepartment.Id);
        Assert.True(late >= 0 && early > late);
        Assert.Equal("Late", afterCommit[late].Data!.RoomNumber);
    }

    [Fact]
    public async Task IdempotencyKey_ReplaysResult_DetectsReuse_AndIsScopedPerUser()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(a.TenantAdmin.Client, a, a.Doctor.UserId, 2);
        var key = $"walkin-{Guid.NewGuid():N}";
        var request = new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slots[0].Id);

        var first = await SendAsync(a.Reception.Client, HttpMethod.Post, "/api/hospital-bookings/bookings/walk-in", request, key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.False(first.Headers.Contains(IdempotencyHeaders.Replayed));
        var created = (await first.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;

        var retry = await SendAsync(a.Reception.Client, HttpMethod.Post, "/api/hospital-bookings/bookings/walk-in", request, key);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal("true", retry.Headers.GetValues(IdempotencyHeaders.Replayed).Single());
        Assert.Equal(first.Headers.Location, retry.Headers.Location);
        Assert.Equal(created.Id, (await retry.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!.Id);
        Assert.Equal(1, await CountBookingsAsync(patient.PatientId));

        await ScenarioHelper.AssertErrorAsync(
            await SendAsync(a.Reception.Client, HttpMethod.Post, "/api/hospital-bookings/bookings/walk-in", request with { ScheduleSlotId = slots[1].Id }, key),
            HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED");
        await ScenarioHelper.AssertErrorAsync(
            await SendAsync(a.Reception.Client, HttpMethod.Post, "/api/hospital-bookings/bookings/walk-in", request, "short"),
            HttpStatusCode.BadRequest, "IDEMPOTENCY_KEY_INVALID");

        // The same key from another user is a different operation: it runs, and its final error is replayed too.
        var checkInKey = $"checkin-{Guid.NewGuid():N}";
        var checkInPath = $"/api/hospital-bookings/bookings/{created.Id}/check-in";
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(a.Reception.Client, HttpMethod.Post, checkInPath, null, checkInKey)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await SendAsync(a.TenantAdmin.Client, HttpMethod.Post, checkInPath, null, checkInKey), HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        var replayedError = await SendAsync(a.TenantAdmin.Client, HttpMethod.Post, checkInPath, null, checkInKey);
        await ScenarioHelper.AssertErrorAsync(replayedError, HttpStatusCode.Conflict, "INVALID_STATUS_TRANSITION");
        Assert.True(replayedError.Headers.Contains(IdempotencyHeaders.Replayed));

        // A client-generated id that already exists is a conflict, not a second record.
        var clientId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await a.Reception.Client.PostAsJsonAsync("/api/hospital-bookings/bookings/walk-in",
            request with { ScheduleSlotId = slots[1].Id, Id = clientId }, TestAuthHelper.JsonOptions)).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.PostAsJsonAsync("/api/hospital-bookings/bookings/walk-in",
            request with { ScheduleSlotId = slots[1].Id, Id = clientId }, TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
    }

    [Fact]
    public async Task IdempotencyKey_ConcurrentRetries_CreateOneRecord()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(a.TenantAdmin.Client, a, a.Doctor.UserId, 1);
        var key = $"walkin-{Guid.NewGuid():N}";
        var request = new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slots[0].Id);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            SendAsync(a.Reception.Client, HttpMethod.Post, "/api/hospital-bookings/bookings/walk-in", request, key)));

        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        foreach (var conflict in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            await ScenarioHelper.AssertErrorAsync(conflict, HttpStatusCode.Conflict, "IDEMPOTENCY_KEY_IN_PROGRESS");
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Created && !r.Headers.Contains(IdempotencyHeaders.Replayed));
        Assert.Equal(1, await CountBookingsAsync(patient.PatientId));
    }

    [Fact]
    public async Task SyncBatch_AppliesQueuedOperationsInOrder_WithPerOperationResults()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var b = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(a.TenantAdmin.Client, a, a.Doctor.UserId, 1);
        var otherSlots = await ScenarioHelper.CreateSlotsAsync(b.TenantAdmin.Client, b, b.Doctor.UserId, 1);
        var otherTenantBooking = await CreateWalkInAsync(b.Reception.Client, patient.PatientId, otherSlots[0].Id, Guid.NewGuid());

        var bookingId = Guid.NewGuid();
        var operations = new List<SyncBatchOperation>
        {
            Op("POST", "/api/hospital-bookings/bookings/walk-in", new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slots[0].Id, Id: bookingId)),
            Op("POST", $"/api/hospital-bookings/bookings/{bookingId}/check-in", null),
            Op("POST", $"/api/hospital-bookings/bookings/{bookingId}/check-in", null),
            Op("POST", $"/api/hospital-bookings/bookings/{otherTenantBooking.Id}/cancel", new CancelBookingRequest("Offline cancel")),
            Op("POST", $"/api/hospital-bookings/bookings/{bookingId}/visit", new CompleteVisitRequest("Diagnosis")),
            Op("POST", "/api/hospital-bookings/bookings/walk-in", new { patientId = "not-a-guid" })
        };

        var first = await PostBatchAsync(a.Reception.Client, operations);
        Assert.Equal(operations.Select(o => o.OperationId), first.Results.Select(r => r.OperationId));
        Assert.True(first.Results[0].Status == SyncBatchOperationStatus.Applied, $"{first.Results[0].StatusCode} {first.Results[0].Code} {first.Results[0].Message}");
        Assert.Equal(201, first.Results[0].StatusCode);
        Assert.Equal(bookingId, first.Results[0].Response!.Value.GetProperty("id").GetGuid());
        Assert.Equal(SyncBatchOperationStatus.Applied, first.Results[1].Status);
        AssertResult(first.Results[2], SyncBatchOperationStatus.Conflict, 409, "INVALID_STATUS_TRANSITION");
        AssertResult(first.Results[3], SyncBatchOperationStatus.Rejected, 404, "BOOKING_NOT_FOUND");
        AssertResult(first.Results[4], SyncBatchOperationStatus.Rejected, 403, "FORBIDDEN");
        Assert.Equal(SyncBatchOperationStatus.Rejected, first.Results[5].Status);
        Assert.Equal(400, first.Results[5].StatusCode);

        // Retrying the same queue (same keys) replays every finished operation instead of applying it again.
        var retry = await PostBatchAsync(a.Reception.Client, operations);
        Assert.Equal(SyncBatchOperationStatus.Duplicate, retry.Results[0].Status);
        Assert.Equal(SyncBatchOperationStatus.Duplicate, retry.Results[1].Status);
        AssertResult(retry.Results[2], SyncBatchOperationStatus.Conflict, 409, "INVALID_STATUS_TRANSITION");
        Assert.Equal(1, await CountBookingsAsync(patient.PatientId, a.CenterId));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.Equal(BookingStatus.CheckedIn, (await db.Bookings.AsNoTracking().SingleAsync(x => x.Id == bookingId)).Status);
            Assert.Equal(BookingStatus.Confirmed, (await db.Bookings.AsNoTracking().SingleAsync(x => x.Id == otherTenantBooking.Id)).Status);
        }
    }

    [Fact]
    public async Task SyncBatch_RefusesUnsafeOperations_AndGrantsNothingBeyondTheCallersRole()
    {
        var s = new ScenarioHelper(_factory);
        var a = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        var slots = await ScenarioHelper.CreateSlotsAsync(a.TenantAdmin.Client, a, a.Doctor.UserId, 1);
        var walkIn = new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, ScheduleSlotId: slots[0].Id);

        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Root.PostAsJsonAsync("/api/sync/batch", new SyncBatchRequest([Op("POST", "/api/hospital-bookings/bookings/walk-in", walkIn)]), TestAuthHelper.JsonOptions)).StatusCode);

        var superAdminResult = await PostBatchAsync(sa, [Op("POST", "/api/hospital-bookings/bookings/walk-in", walkIn)]);
        AssertResult(superAdminResult.Results[0], SyncBatchOperationStatus.Rejected, 403, "FORBIDDEN");

        // Endpoints whose responses carry secrets are never batched.
        var secretResult = await PostBatchAsync(a.TenantAdmin.Client, [Op("POST", $"/api/tenant/payments/{Guid.NewGuid()}/approval-codes", null)]);
        AssertResult(secretResult.Results[0], SyncBatchOperationStatus.Rejected, 400, "BATCH_OPERATION_NOT_SUPPORTED");

        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.PostAsJsonAsync("/api/sync/batch",
            new SyncBatchRequest([Op("POST", "/api/core/auth/logout", null)]), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.PostAsJsonAsync("/api/sync/batch",
            new SyncBatchRequest([Op("POST", "/api/sync/batch", null)]), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.PostAsJsonAsync("/api/sync/batch",
            new SyncBatchRequest([Op("GET", "/api/hospital-bookings/bookings", null)]), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var duplicate = Op("POST", "/api/hospital-bookings/bookings/walk-in", walkIn);
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.PostAsJsonAsync("/api/sync/batch",
            new SyncBatchRequest([duplicate, duplicate]), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await a.Reception.Client.PostAsJsonAsync("/api/sync/batch",
            new SyncBatchRequest([duplicate with { IdempotencyKey = "bad key" }]), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "IDEMPOTENCY_KEY_INVALID");

        Assert.Equal(0, await CountBookingsAsync(patient.PatientId, a.CenterId));
    }

    private static void AssertResult(SyncBatchOperationResult result, SyncBatchOperationStatus status, int statusCode, string code)
    {
        Assert.Equal(status, result.Status);
        Assert.Equal(statusCode, result.StatusCode);
        Assert.Equal(code, result.Code);
    }

    private static SyncBatchOperation Op(string method, string path, object? body)
        => new(
            Guid.NewGuid(),
            $"op-{Guid.NewGuid():N}",
            method,
            path,
            body is null ? null : JsonSerializer.SerializeToElement(body, TestAuthHelper.JsonOptions));

    private static async Task<SyncBatchResponse> PostBatchAsync(HttpClient client, List<SyncBatchOperation> operations)
    {
        var res = await client.PostAsJsonAsync("/api/sync/batch", new SyncBatchRequest(operations), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<SyncBatchResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(body);
        Assert.Equal(operations.Count, body.Results.Count);
        return body;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, string key)
    {
        var message = new HttpRequestMessage(method, path);
        if (body is not null)
            message.Content = new StringContent(JsonSerializer.Serialize(body, TestAuthHelper.JsonOptions), Encoding.UTF8, "application/json");
        message.Headers.Add(IdempotencyHeaders.Key, key);
        return client.SendAsync(message);
    }

    private static async Task<BookingResponse> CreateWalkInAsync(HttpClient client, Guid patientId, Guid slotId, Guid id)
    {
        var res = await client.PostAsJsonAsync("/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patientId, BookingPaymentMethod.Cash, ScheduleSlotId: slotId, Id: id), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<BookingResponse>(TestAuthHelper.JsonOptions))!;
    }

    private async Task<int> CountBookingsAsync(Guid patientId, Guid? centerId = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
        return await db.Bookings.AsNoTracking().CountAsync(x => x.PatientId == patientId && (centerId == null || x.HospitalCenterId == centerId));
    }

    private static async Task<SyncFeedResponse<T>> GetPageAsync<T>(HttpClient client, string url, string? cursor) where T : class
    {
        var full = cursor is null ? url : $"{url}{(url.Contains('?') ? '&' : '?')}cursor={cursor}";
        var res = await client.GetAsync(full);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<SyncFeedResponse<T>>(TestAuthHelper.JsonOptions))!;
    }

    // Reads every page from the cursor. A change becomes visible once no older transaction is still open anywhere in the
    // database server, so callers waiting for a specific change poll briefly.
    private static async Task<(List<SyncChange<T>> Changes, string Cursor)> DrainAsync<T>(
        HttpClient client,
        string url,
        string? cursor,
        Func<List<SyncChange<T>>, bool>? until = null) where T : class
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        var all = new List<SyncChange<T>>();
        while (true)
        {
            var page = await GetPageAsync<T>(client, url, cursor);
            all.AddRange(page.Changes);
            cursor = page.NextCursor;
            if (page.HasMore)
                continue;
            if (until is null || until(all) || DateTime.UtcNow > deadline)
                return (all, cursor);
            await Task.Delay(200);
        }
    }
}
