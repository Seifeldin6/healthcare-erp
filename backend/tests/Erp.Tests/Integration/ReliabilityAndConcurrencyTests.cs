using System.Net;
using System.Net.Http.Json;
using System.Text;
using Erp.Api;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Handlers;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class ReliabilityAndConcurrencyTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ReliabilityAndConcurrencyTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    // Fails while FailuresRemaining > 0 (or always when FailAlways), then succeeds; counts every delivery.
    private sealed class FlakyState
    {
        public int FailuresRemaining;
        public bool FailAlways;
        public int Calls;
    }

    private sealed class FlakyRescheduleHandler(FlakyState state) : INotificationHandler<BookingRescheduledIntegrationEvent>
    {
        public Task Handle(BookingRescheduledIntegrationEvent notification, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref state.Calls);
            if (state.FailAlways || Interlocked.Decrement(ref state.FailuresRemaining) >= 0)
                throw new InvalidOperationException("Flaky downstream system is unavailable.");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ThrowingHandler_DoesNotFailTheRequest_AndTheEventIsRetriedUntilItSucceeds()
    {
        var state = new FlakyState { FailuresRemaining = 2 };
        await using var factory = FlakyFactory(state);
        var s = new ScenarioHelper(factory);
        var (patient, booking, targetSlotId, tenant) = await BookForRescheduleAsync(s);

        var res = await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/reschedule", new RescheduleBookingRequest(targetSlotId, "Doctor late"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var message = await FindOutboxMessageAsync<HospitalBookingsDbContext>(factory, nameof(BookingRescheduledIntegrationEvent), booking.Id);
        Assert.Equal(OutboxMessageStatus.Pending, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Contains("FlakyRescheduleHandler", message.LastError);
        Assert.True(message.NextAttemptAtUtc > DateTimeOffset.UtcNow);

        // The healthy handler (patient notification) already ran once and is not repeated on retries
        Assert.Equal(1, await CountNotificationsAsync(factory, patient.UserId, "BOOKING_RESCHEDULED"));

        var dispatcher = factory.Services.GetRequiredService<IIntegrationEventDispatcher>();
        for (var attempt = 2; attempt <= 3; attempt++)
        {
            await MakeDueAsync<HospitalBookingsDbContext>(factory, message.Id);
            await dispatcher.DispatchDueAsync(CancellationToken.None);
        }

        var processed = await FindOutboxMessageAsync<HospitalBookingsDbContext>(factory, nameof(BookingRescheduledIntegrationEvent), booking.Id);
        Assert.Equal(OutboxMessageStatus.Processed, processed.Status);
        Assert.Equal(3, processed.Attempts);
        Assert.Null(processed.LastError);
        Assert.Equal(3, state.Calls);
        Assert.Equal(1, await CountNotificationsAsync(factory, patient.UserId, "BOOKING_RESCHEDULED"));
    }

    [Fact]
    public async Task SameEventDeliveredTwice_IsProcessedOnce()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);

        // Redelivery of a processed message (as after a crash between handling and marking it processed)
        var message = await FindOutboxMessageAsync<HospitalBookingsDbContext>(_factory, nameof(HospitalBookingPaidIntegrationEvent), booking.Id);
        Assert.Equal(OutboxMessageStatus.Processed, message.Status);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            await db.Set<OutboxMessage>().Where(m => m.Id == message.Id).ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Status, OutboxMessageStatus.Pending)
                .SetProperty(m => m.NextAttemptAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
        }
        await _factory.Services.GetRequiredService<IIntegrationEventDispatcher>().DispatchDueAsync(CancellationToken.None);

        using (var scope = _factory.Services.CreateScope())
        {
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(1, await coreDb.Payments.AsNoTracking().CountAsync(p => p.ReferenceEntityId == booking.Id));
            Assert.Equal(2, await coreDb.Set<InboxMessage>().AsNoTracking().CountAsync(i => i.EventId == message.Id));
        }
        Assert.Equal(1, await CountNotificationsAsync(_factory, patient.UserId, "BOOKING_CONFIRMED"));

        // Two concurrent deliveries of one event to the same handler: the inbox key lets exactly one through
        var duplicate = new BookingRescheduledIntegrationEvent(booking.Id, patient.PatientId, tenant.CenterId, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), "Duplicate delivery", DateTimeOffset.UtcNow);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            var handler = scope.ServiceProvider.GetServices<INotificationHandler<BookingRescheduledIntegrationEvent>>().OfType<NotificationEventHandlers>().Single();
            await handler.Handle(duplicate, CancellationToken.None);
        }));
        Assert.Equal(1, await CountNotificationsAsync(_factory, patient.UserId, "BOOKING_RESCHEDULED"));
    }

    [Fact]
    public async Task DeadLetteredEvent_IsVisibleToThePlatformOwner_AndCanBeRequeued()
    {
        var state = new FlakyState { FailAlways = true };
        await using var factory = FlakyFactory(state, maxAttempts: 2);
        var s = new ScenarioHelper(factory);
        var (patient, booking, targetSlotId, tenant) = await BookForRescheduleAsync(s);

        Assert.Equal(HttpStatusCode.OK, (await tenant.TenantAdmin.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{booking.Id}/reschedule", new RescheduleBookingRequest(targetSlotId, "Doctor late"), TestAuthHelper.JsonOptions)).StatusCode);
        var message = await FindOutboxMessageAsync<HospitalBookingsDbContext>(factory, nameof(BookingRescheduledIntegrationEvent), booking.Id);
        await MakeDueAsync<HospitalBookingsDbContext>(factory, message.Id);
        await factory.Services.GetRequiredService<IIntegrationEventDispatcher>().DispatchDueAsync(CancellationToken.None);

        var deadLettered = await FindOutboxMessageAsync<HospitalBookingsDbContext>(factory, nameof(BookingRescheduledIntegrationEvent), booking.Id);
        Assert.Equal(OutboxMessageStatus.DeadLettered, deadLettered.Status);
        Assert.NotNull(deadLettered.DeadLetteredAtUtc);

        var sa = await s.LoginAsync("superadmin@erp.local");
        var overview = await sa.GetFromJsonAsync<AdminOutboxEndpoints.OutboxOverviewResponse>("/api/admin/outbox?status=DeadLettered&take=200", TestAuthHelper.JsonOptions);
        var listed = Assert.Single(overview!.Messages, m => m.Id == message.Id);
        Assert.Equal("HospitalBookings", listed.Module);
        Assert.Contains("FlakyRescheduleHandler", listed.LastError);
        Assert.True(overview.Modules.Single(m => m.Module == "HospitalBookings").DeadLettered >= 1);

        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.GetAsync("/api/admin/outbox"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.GetAsync("/api/admin/outbox"), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await Requeue(sa, "HospitalBookings", message.Id, ""), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await Requeue(sa, "HospitalBookings", Guid.NewGuid(), "Retry"), HttpStatusCode.NotFound, "OUTBOX_MESSAGE_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await Requeue(sa, "Core", message.Id, "Retry"), HttpStatusCode.NotFound, "OUTBOX_MESSAGE_NOT_FOUND");

        state.FailAlways = false;
        Assert.Equal(HttpStatusCode.OK, (await Requeue(sa, "HospitalBookings", message.Id, "Downstream fixed")).StatusCode);
        Assert.Equal(OutboxMessageStatus.Processed, (await FindOutboxMessageAsync<HospitalBookingsDbContext>(factory, nameof(BookingRescheduledIntegrationEvent), booking.Id)).Status);

        using var scope = factory.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<CoreDbContext>().AuditLogs.AsNoTracking()
            .AnyAsync(a => a.ActionType == AuditActionType.RequeueOutboxMessage && a.EntityId == message.Id.ToString()));
    }

    [Fact]
    public async Task ConcurrentCancellationsOfOneConsultation_OneSucceeds_TheOtherGets409()
    {
        var s = new ScenarioHelper(_factory);
        var consultant = await s.LoginAsync("consultant@erp.local");
        var patient = await s.RegisterPatientAsync();
        var consultation = await CreatePaidConsultationAsync(patient.Client, consultant);

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => patient.Client.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/cancel", new ConsultationEndpoints.CancelConsultationRequest("Changed my mind"), TestAuthHelper.JsonOptions)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var loser = responses.Single(r => r.StatusCode != HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
        Assert.Contains((await loser.Content.ReadFromJsonAsync<ErrorResponse>(TestAuthHelper.JsonOptions))!.Code, new[] { "CONCURRENCY_CONFLICT", "ALREADY_CANCELLED" });
        Assert.Equal(1, await CountNotificationsAsync(_factory, patient.UserId, "CONSULTATION_CANCELLED"));

        // The token itself: two contexts that read the same version cannot both save
        var other = await CreateInstantConsultationAsync(patient.Client);
        using var scopeA = _factory.Services.CreateScope();
        using var scopeB = _factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<ConsultationsDbContext>();
        var copyA = await dbA.Consultations.SingleAsync(c => c.Id == other.Id);
        var copyB = await dbB.Consultations.SingleAsync(c => c.Id == other.Id);
        copyA.Cancel("first", patient.UserId);
        copyB.Cancel("second", patient.UserId);
        await dbA.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
    }

    [Fact]
    public async Task ConcurrentOnlineBookings_GetUniqueQueueNumbers_AndPositionsHaveNoGaps()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 6);
        var patients = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => s.RegisterPatientAsync()));

        var bookings = await Task.WhenAll(slots.Select((slot, i) => ScenarioHelper.BookOnlineAsync(patients[i].Client, slot.Id)));
        Assert.Equal(6, bookings.Select(b => b.QueueNumber).Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 6), bookings.Select(b => b.QueueNumber).Order());

        // A cancellation leaves a gap in ticket numbers but not in the active queue positions
        var cancelled = bookings.OrderBy(b => b.QueueNumber).ElementAt(2);
        Assert.Equal(HttpStatusCode.OK, (await tenant.Reception.Client.PostAsJsonAsync(
            $"/api/hospital-bookings/bookings/{cancelled.Id}/cancel", new CancelBookingRequest("Patient called"), TestAuthHelper.JsonOptions)).StatusCode);

        var list = await tenant.Reception.Client.GetFromJsonAsync<PagedResult<BookingResponse>>(
            $"/api/hospital-bookings/bookings?hospitalCenterId={tenant.CenterId}&pageNumber=1&pageSize=50", TestAuthHelper.JsonOptions);
        var active = list!.Items.Where(b => b.Status != "Cancelled").OrderBy(b => b.QueueNumber).ToList();
        Assert.Equal(Enumerable.Range(1, 5), active.Select(b => b.QueuePosition!.Value));
        Assert.Null(list.Items.Single(b => b.Id == cancelled.Id).QueuePosition);
    }

    [Fact]
    public async Task ConcurrentWalkInsAndSlotCreation_ForOneDoctorWindow_AllowOnlyOne()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var start = ScenarioHelper.FutureStart();

        var walkIns = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => tenant.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, HospitalCenterId: tenant.CenterId, DepartmentId: tenant.DepartmentId,
                DoctorUserId: tenant.Doctor.UserId, ScheduledStartUtc: start, ScheduledEndUtc: start.AddMinutes(30)),
            TestAuthHelper.JsonOptions)));
        Assert.Equal(1, walkIns.Count(r => r.StatusCode == HttpStatusCode.Created));
        foreach (var rejected in walkIns.Where(r => r.StatusCode != HttpStatusCode.Created))
            await ScenarioHelper.AssertErrorAsync(rejected, HttpStatusCode.Conflict, "SLOT_UNAVAILABLE");

        // A slot cannot be published over the walk-in, and a walk-in cannot be placed over any slot
        await ScenarioHelper.AssertErrorAsync(await tenant.TenantAdmin.Client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(tenant.CenterId, tenant.DepartmentId, tenant.Doctor.UserId, "Doctor", "InternalMedicine", start, start.AddMinutes(30), 100m),
            TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "SLOT_OVERLAP");

        var later = start.AddHours(3);
        var slotCreations = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => tenant.TenantAdmin.Client.PostAsJsonAsync(
            "/api/hospital-bookings/schedules/slots",
            new CreateScheduleSlotsRequest(tenant.CenterId, tenant.DepartmentId, tenant.Doctor.UserId, "Doctor", "InternalMedicine", later, later.AddMinutes(30), 100m),
            TestAuthHelper.JsonOptions)));
        Assert.Equal(1, slotCreations.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(slotCreations.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        await ScenarioHelper.AssertErrorAsync(await tenant.Reception.Client.PostAsJsonAsync(
            "/api/hospital-bookings/bookings/walk-in",
            new CreateWalkInBookingRequest(patient.PatientId, BookingPaymentMethod.Cash, HospitalCenterId: tenant.CenterId, DepartmentId: tenant.DepartmentId,
                DoctorUserId: tenant.Doctor.UserId, ScheduledStartUtc: later.AddMinutes(10), ScheduledEndUtc: later.AddMinutes(20)),
            TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "SLOT_UNAVAILABLE");
    }

    [Fact]
    public async Task TwoSuperAdminsDeactivatingEachOther_LeaveAtLeastOneActive()
    {
        var s = new ScenarioHelper(_factory);
        var seeded = await s.LoginAsync("superadmin@erp.local");
        var x = await CreateSuperAdminAsync(s, seeded);
        var y = await CreateSuperAdminAsync(s, seeded);

        List<Guid> others;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            others = await db.Users.Where(u => u.Role == UserRole.SuperAdmin && u.IsActive && u.Id != x.UserId && u.Id != y.UserId).Select(u => u.Id).ToListAsync();
            await db.Users.Where(u => others.Contains(u.Id)).ExecuteUpdateAsync(setters => setters.SetProperty(u => u.IsActive, false));
        }

        try
        {
            var responses = await Task.WhenAll(
                x.Client.PatchAsJsonAsync($"/api/admin/superadmins/{y.UserId}/status", new AdminEndpoints.UpdateAccountStatusRequest(false, "Race"), TestAuthHelper.JsonOptions),
                y.Client.PatchAsJsonAsync($"/api/admin/superadmins/{x.UserId}/status", new AdminEndpoints.UpdateAccountStatusRequest(false, "Race"), TestAuthHelper.JsonOptions));

            Assert.True(responses.Count(r => r.StatusCode == HttpStatusCode.OK) <= 1);
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.True(await db.Users.AsNoTracking().CountAsync(u => (u.Id == x.UserId || u.Id == y.UserId) && u.IsActive) >= 1);
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            await db.Users.Where(u => others.Contains(u.Id)).ExecuteUpdateAsync(setters => setters.SetProperty(u => u.IsActive, true));
        }
    }

    [Fact]
    public async Task DuplicatePhoneRegistration_Returns409DuplicateResource()
    {
        var s = new ScenarioHelper(_factory);
        var phone = ScenarioHelper.RandomPhone();
        Assert.Equal(HttpStatusCode.OK, (await RegisterRawAsync(s.Root, phone)).StatusCode);

        var duplicate = await RegisterRawAsync(s.Root, phone);
        await ScenarioHelper.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        var body = await duplicate.Content.ReadAsStringAsync();
        Assert.DoesNotContain("23505", body);
        Assert.DoesNotContain("IX_", body);
    }

    [Fact]
    public async Task TenantReprovisioning_RecreatesAMissingCenter_Idempotently()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var clinicId = await CreateTenantAsync(sa, TenantType.Clinic);
        var pharmacyId = await CreateTenantAsync(sa, TenantType.Pharmacy);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.Equal(HospitalCenterType.Clinic, (await db.HospitalCenters.AsNoTracking().SingleAsync(h => h.TenantId == clinicId)).CenterType);
            Assert.False(await db.HospitalCenters.AsNoTracking().AnyAsync(h => h.TenantId == pharmacyId));
            await db.HospitalCenters.Where(h => h.TenantId == tenant.TenantId).ExecuteUpdateAsync(setters => setters.SetProperty(h => h.IsDeleted, true));
        }

        await ScenarioHelper.AssertErrorAsync(await Reprovision(sa, tenant.TenantId, ""), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await Reprovision(sa, Guid.NewGuid(), "Missing"), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await Reprovision(sa, pharmacyId, "Missing"), HttpStatusCode.Conflict, "TENANT_NOT_PROVISIONABLE");
        await ScenarioHelper.AssertErrorAsync(await Reprovision(tenant.TenantAdmin.Client, tenant.TenantId, "Self"), HttpStatusCode.Forbidden, "FORBIDDEN");

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Reprovision(sa, tenant.TenantId, "Center was missing")));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            Assert.Equal(1, await db.HospitalCenters.AsNoTracking().CountAsync(h => h.TenantId == tenant.TenantId && !h.IsDeleted));
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.Equal(3, await coreDb.AuditLogs.AsNoTracking().CountAsync(a => a.ActionType == AuditActionType.ReprovisionTenant && a.EntityId == tenant.TenantId.ToString()));
        }
    }

    [Fact]
    public async Task DistributedCacheProvider_IsSelectedByConfiguration()
    {
        Assert.IsType<Microsoft.Extensions.Caching.Distributed.MemoryDistributedCache>(
            _factory.Services.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>());

        // Redis connects lazily, so the registration can be checked without a running server
        await using var redis = WithCache("Redis", "localhost:1");
        Assert.Equal("RedisCache", redis.Services.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>().GetType().Name);

        await using var unknown = WithCache("Memcached", null);
        Assert.Contains("Cache:Provider", Assert.ThrowsAny<Exception>(() => unknown.CreateClient()).ToString());

        await using var missingConnection = WithCache("Redis", "");
        Assert.Contains("Cache:RedisConnection", Assert.ThrowsAny<Exception>(() => missingConnection.CreateClient()).ToString());
    }

    private WebApplicationFactory<Program> WithCache(string provider, string? connection)
        => _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cache:Provider"] = provider,
            ["Cache:RedisConnection"] = connection
        })));

    private WebApplicationFactory<Program> FlakyFactory(FlakyState state, int? maxAttempts = null)
        => _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
                services.AddTransient<INotificationHandler<BookingRescheduledIntegrationEvent>>(_ => new FlakyRescheduleHandler(state)));
            if (maxAttempts.HasValue)
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Outbox:MaxAttempts"] = maxAttempts.Value.ToString()
                }));
        });

    private static async Task<(PatientScenario Patient, BookingResponse Booking, Guid TargetSlotId, TenantScenario Tenant)> BookForRescheduleAsync(ScenarioHelper s)
    {
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 2);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);
        return (patient, booking, slots[1].Id, tenant);
    }

    private static async Task<OutboxMessage> FindOutboxMessageAsync<TContext>(WebApplicationFactory<Program> factory, string eventName, Guid referenceId)
        where TContext : DbContext
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var candidates = await db.Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.EventType.Contains(eventName))
            .ToListAsync();
        return candidates.Single(m => m.Payload.Contains(referenceId.ToString()));
    }

    private static async Task MakeDueAsync<TContext>(WebApplicationFactory<Program> factory, Guid messageId)
        where TContext : DbContext
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TContext>().Set<OutboxMessage>()
            .Where(m => m.Id == messageId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.NextAttemptAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
    }

    private static async Task<int> CountNotificationsAsync(WebApplicationFactory<Program> factory, Guid userId, string type)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Notifications.AsNoTracking()
            .CountAsync(n => n.RecipientUserId == userId && n.Type == type);
    }

    private static Task<HttpResponseMessage> Requeue(HttpClient client, string module, Guid messageId, string reason)
        => client.PostAsJsonAsync($"/api/admin/outbox/{module}/{messageId}/requeue", new AdminOutboxEndpoints.RequeueOutboxMessageRequest(reason), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> Reprovision(HttpClient client, Guid tenantId, string reason)
        => client.PostAsJsonAsync($"/api/admin/tenants/{tenantId}/provision", new AdminEndpoints.ReprovisionTenantRequest(reason), TestAuthHelper.JsonOptions);

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreateInstantConsultationAsync(HttpClient patientClient)
    {
        var res = await patientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(ConsultationsDbSeeder.DefaultConsultantProfileId, "Back pain", true),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions))!;
    }

    private static async Task<ConsultationEndpoints.ConsultationResponse> CreatePaidConsultationAsync(HttpClient patientClient, HttpClient consultantClient)
    {
        var consultation = await CreateInstantConsultationAsync(patientClient);
        Assert.Equal(HttpStatusCode.OK, (await consultantClient.PostAsJsonAsync(
            $"/api/consultations/{consultation.Id}/accept", new ConsultationEndpoints.AcceptConsultationRequest(null), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patientClient.PostAsJsonAsync(
            "/api/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(consultation.Id, consultation.AgreedFeeAmount), TestAuthHelper.JsonOptions)).StatusCode);
        return consultation;
    }

    private static async Task<StaffMember> CreateSuperAdminAsync(ScenarioHelper s, HttpClient seeded)
    {
        var email = $"b5.sa.{Guid.NewGuid():N}@erp.local";
        var res = await seeded.PostAsJsonAsync(
            "/api/admin/superadmins", new AdminEndpoints.CreateSuperAdminRequest(email, ScenarioHelper.RandomPhone(), "Password123!", "Batch5 SuperAdmin"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var user = (await res.Content.ReadFromJsonAsync<AdminEndpoints.AdminUserResponse>(TestAuthHelper.JsonOptions))!;
        return new StaffMember(user.Id, await s.LoginAsync(email));
    }

    private static async Task<Guid> CreateTenantAsync(HttpClient sa, TenantType type)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var res = await sa.PostAsJsonAsync(
            "/api/admin/tenants",
            new AdminEndpoints.CreateTenantRequest(
                Name: $"Batch5 {type} {suffix}",
                TenantType: type,
                SubscriptionPlan: SubscriptionPlan.Enterprise,
                AdminEmail: $"b5.admin.{suffix}@erp.local",
                AdminPhoneNumber: ScenarioHelper.RandomPhone(),
                AdminPassword: "Password123!",
                AdminFullName: $"Batch5 Admin {suffix}",
                SubscriptionStatus: SubscriptionStatus.Active,
                SubscriptionExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(30)),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<AdminEndpoints.TenantProvisionedResponse>(TestAuthHelper.JsonOptions))!.Tenant.Id;
    }

    private static Task<HttpResponseMessage> RegisterRawAsync(HttpClient client, string phone)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var payload = $$"""
        {
          "email": "b5.dup.{{suffix}}@erp.local",
          "phoneNumber": "{{phone}}",
          "password": "Password123!",
          "fullName": "Duplicate Phone {{suffix}}",
          "nationalId": "29{{Random.Shared.NextInt64(100000000000, 999999999999)}}",
          "dateOfBirth": "1991-04-10",
          "gender": "Female",
          "bloodType": "APositive",
          "weightKg": 60.0,
          "heightCm": 160.0
        }
        """;
        return client.PostAsync("/api/core/auth/register-patient", new StringContent(payload, Encoding.UTF8, "application/json"));
    }
}
