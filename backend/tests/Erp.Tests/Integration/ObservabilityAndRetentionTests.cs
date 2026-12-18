using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Erp.Api.Middleware;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Billing;
using Erp.Modules.Core.Services.Notifications;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Observability;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Xunit;

namespace Erp.Tests.Integration;

// Per-tenant API rate limits, liveness and readiness, notification delivery retention, billing cache eviction across
// API instances, and the telemetry that leaves the process (route templates only, no identifiers).
[Collection("IntegrationTests")]
public class ObservabilityAndRetentionTests
{
    private const string Admin = "/api/v1/admin";
    private const string Inbox = "/api/v1/core/notifications?pageNumber=1&pageSize=1";

    private readonly ErpTestWebApplicationFactory _factory;

    public ObservabilityAndRetentionTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task TenantRateLimit_ThrottlesTheBusyTenantOnly_FromItsPlan()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var busy = await s.ProvisionTenantAsync();
        var quiet = await s.ProvisionTenantAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/billing/plans",
            new BillingEndpoints.CreateTenantPlanRequest($"bad-{suffix}", "Bad", ApiRequestsPerMinute: 0), TestAuthHelper.JsonOptions),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var unlimited = await sa.PostAsJsonAsync($"{Admin}/billing/plans",
            new BillingEndpoints.CreateTenantPlanRequest($"open-{suffix}", "Open"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, unlimited.StatusCode);
        var openPlan = (await unlimited.Content.ReadFromJsonAsync<BillingEndpoints.TenantPlanResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Null(openPlan.ApiRequestsPerMinute);
        Assert.Equal(1_000_000, openPlan.EffectiveApiRequestsPerMinute);

        var created = await sa.PostAsJsonAsync($"{Admin}/billing/plans",
            new BillingEndpoints.CreateTenantPlanRequest($"rate-{suffix}", "Rate limited", ApiRequestsPerMinute: 4, Reason: "Rate limit test"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var plan = (await created.Content.ReadFromJsonAsync<BillingEndpoints.TenantPlanResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(4, plan.EffectiveApiRequestsPerMinute);

        Assert.Equal(HttpStatusCode.OK, (await sa.PutAsJsonAsync($"{Admin}/tenants/{busy.TenantId}/plan",
            new BillingEndpoints.ChangeTenantPlanRequest(plan.Id, "Rate limit test"), TestAuthHelper.JsonOptions)).StatusCode);

        // The plan applies at once, and the budget is shared by every user of the tenant
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await busy.TenantAdmin.Client.GetAsync(Inbox)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await busy.Reception.Client.GetAsync(Inbox)).StatusCode);
        }

        var refused = await busy.Doctor.Client.GetAsync(Inbox);
        await ScenarioHelper.AssertErrorAsync(refused, HttpStatusCode.TooManyRequests, TenantRateLimitMiddleware.ErrorCode);
        Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        await ScenarioHelper.AssertErrorAsync(await busy.TenantAdmin.Client.GetAsync(Inbox), HttpStatusCode.TooManyRequests, TenantRateLimitMiddleware.ErrorCode);

        // Another tenant and the platform owner keep working
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.OK, (await quiet.TenantAdmin.Client.GetAsync(Inbox)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await sa.GetAsync($"{Admin}/billing/plans?pageNumber=1&pageSize=5")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Root.GetAsync("/health")).StatusCode);

        // A higher limit on the plan lifts the block at once
        Assert.Equal(HttpStatusCode.OK, (await sa.PutAsJsonAsync($"{Admin}/billing/plans/{plan.Id}",
            new BillingEndpoints.UpdateTenantPlanRequest("Rate limited", ApiRequestsPerMinute: 100), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await busy.TenantAdmin.Client.GetAsync(Inbox)).StatusCode);
    }

    [Fact]
    public async Task Health_IsLivenessOfTheDatabase_AndReadinessAddsStorageAndRedis_WithoutDetails()
    {
        var root = _factory.CreateClient();
        Assert.Equal("Healthy", await BodyAsync(await root.GetAsync("/health"), HttpStatusCode.OK));
        Assert.Equal("Healthy", await BodyAsync(await root.GetAsync("/health/ready"), HttpStatusCode.OK));

        // Storage down degrades readiness but keeps the instance in service
        await using (var storageDown = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                         services.Replace(ServiceDescriptor.Singleton<IFileStorageService>(new UnavailableStorage())))))
        {
            var client = storageDown.CreateClient();
            Assert.Equal("Degraded", await BodyAsync(await client.GetAsync("/health/ready"), HttpStatusCode.OK));
            Assert.Equal("Healthy", await BodyAsync(await client.GetAsync("/health"), HttpStatusCode.OK));
        }

        // Redis as the cache provider but unreachable: not ready, still alive. Settings that choose registrations are
        // host settings, which Program reads while it builds the service collection.
        await using var redisDown = _factory.WithWebHostBuilder(builder => builder
            .UseSetting("Cache:Provider", "Redis")
            .UseSetting("Cache:RedisConnection", "127.0.0.1:1,connectTimeout=500,abortConnect=false")
            .UseSetting("Cache:RedisInstanceName", $"erp-tests-{Guid.NewGuid():N}:"));
        var redisClient = redisDown.CreateClient();
        Assert.Equal("Unhealthy", await BodyAsync(await redisClient.GetAsync("/health/ready"), HttpStatusCode.ServiceUnavailable));
        Assert.Equal("Healthy", await BodyAsync(await redisClient.GetAsync("/health"), HttpStatusCode.OK));
    }

    [Fact]
    public async Task DeliveryRetention_DeletesOnlyOldFinishedDeliveries_InBatches_AndKeepsTheNotifications()
    {
        var now = DateTimeOffset.UtcNow;
        var old = now.AddDays(-100);
        Guid first, second;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var recipient = await db.Users.AsNoTracking().Select(u => u.Id).FirstAsync();
            var n1 = Notification.Create(recipient, "RETENTION_TEST", "Title", "Message");
            var n2 = Notification.Create(recipient, "RETENTION_TEST", "Title", "Message");
            db.Notifications.AddRange(n1, n2);
            first = n1.Id;
            second = n2.Id;

            var sentOld = NotificationDelivery.Queue(first, NotificationChannel.Push, old);
            sentOld.MarkSent("provider-1", old);
            var failedOld = NotificationDelivery.Queue(first, NotificationChannel.Email, old);
            failedOld.Fail("PROVIDER_ERROR", old);
            var skippedOld = NotificationDelivery.Queue(first, NotificationChannel.Sms, old);
            skippedOld.Skip("CHANNEL_DISABLED", old);
            var queuedOld = NotificationDelivery.Queue(first, NotificationChannel.WhatsApp, old);
            var sentRecent = NotificationDelivery.Queue(second, NotificationChannel.Push, now);
            sentRecent.MarkSent("provider-2", now);
            var sentOld2 = NotificationDelivery.Queue(second, NotificationChannel.Email, old);
            sentOld2.MarkSent("provider-3", old);
            db.NotificationDeliveries.AddRange(sentOld, failedOld, skippedOld, queuedOld, sentRecent, sentOld2);
            await db.SaveChangesAsync();

            var oldIds = new[] { sentOld.Id, failedOld.Id, skippedOld.Id, queuedOld.Id, sentOld2.Id };
            await db.NotificationDeliveries.Where(d => oldIds.Contains(d.Id)).ExecuteUpdateAsync(u => u.SetProperty(d => d.UpdatedAt, old));
        }

        var retention = new NotificationDeliveryRetention(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new NotificationOptions { DeliveryRetentionDays = 90, DeliveryRetentionBatchSize = 2 }),
            NullLogger<NotificationDeliveryRetention>.Instance);
        Assert.True(await retention.PurgeAsync(now, CancellationToken.None) >= 4);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var left = await db.NotificationDeliveries.AsNoTracking()
                .Where(d => d.NotificationId == first || d.NotificationId == second)
                .Select(d => new { d.NotificationId, d.Channel })
                .ToListAsync();
            Assert.Equal(2, left.Count);
            Assert.Contains(left, d => d.NotificationId == first && d.Channel == NotificationChannel.WhatsApp);
            Assert.Contains(left, d => d.NotificationId == second && d.Channel == NotificationChannel.Push);
            Assert.Equal(2, await db.Notifications.CountAsync(n => n.Id == first || n.Id == second));
        }

        Assert.Equal(0, await retention.PurgeAsync(now, CancellationToken.None));
    }

    [Fact]
    public async Task BillingCacheEviction_ReachesEveryInstance_AtOnce()
    {
        var network = new EvictionNetwork();
        await RunEvictionScenarioAsync(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(network);
            services.Replace(ServiceDescriptor.Singleton<IBillingCacheEvictionBus, NetworkEvictionBus>());
        }), assertStaleControl: true);
    }

    [Fact]
    public async Task BillingCacheEviction_OfOneTenant_KeepsOtherTenantsCached()
    {
        await using var instance = _factory.WithWebHostBuilder(_ => { });
        var s = new ScenarioHelper(_factory);
        var changed = await s.ProvisionTenantAsync();
        var untouched = await s.ProvisionTenantAsync();

        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(instance, changed.TenantId));
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(instance, untouched.TenantId));

        // Both tenants change in the database without going through the cache; only the evicted one may reload
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var tenantIds = new[] { changed.TenantId, untouched.TenantId };
            await db.TenantSubscriptionModules
                .Where(m => db.TenantSubscriptions.Any(sub => sub.Id == m.TenantSubscriptionId && tenantIds.Contains(sub.TenantId)))
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.State, SubscriptionModuleState.Suspended));
        }

        instance.Services.GetRequiredService<BillingCache>().EvictTenant(changed.TenantId);

        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(instance, changed.TenantId));
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(instance, untouched.TenantId));

        instance.Services.GetRequiredService<BillingCache>().Apply(new BillingCacheEviction(untouched.TenantId, Plans: false));
        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(instance, untouched.TenantId));
    }

    [RequiresServiceFact("ERP_TEST_REDIS_CONNECTION", "Redis")]
    public async Task BillingCacheEviction_ReachesEveryInstance_OverRedis()
    {
        var prefix = $"erp-tests-{Guid.NewGuid():N}:";
        await RunEvictionScenarioAsync(builder => builder
            .UseSetting("Cache:Provider", "Redis")
            .UseSetting("Cache:RedisConnection", Environment.GetEnvironmentVariable("ERP_TEST_REDIS_CONNECTION"))
            .UseSetting("Cache:RedisInstanceName", prefix), assertStaleControl: false);
    }

    [Fact]
    public async Task Telemetry_ExportsRouteTemplatesAndJobSpans_WithoutIdentifiers()
    {
        var spans = new ConcurrentQueue<Activity>();
        await using var traced = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Telemetry:OtlpEndpoint", "http://127.0.0.1:1");
            builder.UseSetting("Telemetry:OtlpProtocol", "HttpProtobuf");
            builder.ConfigureTestServices(services =>
                services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(new CaptureProcessor(spans))));
        });

        var s = new ScenarioHelper(traced);
        var tenant = await s.ProvisionTenantAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.OK, (await sa.GetAsync($"{Admin}/tenants/{tenant.TenantId}/subscription")).StatusCode);
        await ErpTelemetry.RunJobAsync("telemetry-test", _ => Task.CompletedTask, CancellationToken.None);

        var tenantId = tenant.TenantId.ToString();
        Activity? request = null;
        for (var attempt = 0; attempt < 50 && request is null; attempt++)
        {
            request = spans.FirstOrDefault(a => a.Kind == ActivityKind.Server &&
                                                (a.GetTagItem("http.route") as string)?.EndsWith("/tenants/{tenantId:guid}/subscription", StringComparison.Ordinal) == true);
            if (request is null)
                await Task.Delay(100);
        }

        Assert.NotNull(request);
        Assert.DoesNotContain(tenantId, request!.DisplayName);
        Assert.Contains(spans, a => a.Source.Name == ErpTelemetry.Name && a.DisplayName == "job telemetry-test" && (a.GetTagItem("erp.job") as string) == "telemetry-test");
        foreach (var span in spans)
        {
            Assert.DoesNotContain(tenantId, span.DisplayName);
            Assert.Null(span.GetTagItem("url.path"));
            Assert.Null(span.GetTagItem("url.query"));
            Assert.Null(span.GetTagItem("db.connection_string"));
            Assert.All(span.TagObjects, tag => Assert.DoesNotContain(tenantId, tag.Value?.ToString() ?? string.Empty));
        }
    }

    // Instance A and B run with the bus under test; the tenant's module access is cached on A, B suspends the tenant, and
    // A must see the change on its next read. The control instance has no bus, so it still serves its cached value.
    private async Task RunEvictionScenarioAsync(Action<IWebHostBuilder> configureInstance, bool assertStaleControl)
    {
        await using var instanceA = _factory.WithWebHostBuilder(configureInstance);
        await using var instanceB = _factory.WithWebHostBuilder(configureInstance);
        var tenant = await new ScenarioHelper(_factory).ProvisionTenantAsync();

        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(instanceA, tenant.TenantId));
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(instanceB, tenant.TenantId));
        Assert.Equal(ModuleAccess.Enabled, await AccessAsync(_factory, tenant.TenantId));

        var sa = await new ScenarioHelper(instanceB).LoginAsync("superadmin@erp.local");
        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"{Admin}/tenants/{tenant.TenantId}/subscription/suspend",
            new BillingEndpoints.SubscriptionReasonRequest("Eviction test"), TestAuthHelper.JsonOptions)).StatusCode);

        Assert.Equal(ModuleAccess.ReadOnly, await AccessAsync(instanceB, tenant.TenantId));
        var seenOnA = ModuleAccess.Enabled;
        for (var attempt = 0; attempt < 30 && seenOnA != ModuleAccess.ReadOnly; attempt++)
        {
            seenOnA = await AccessAsync(instanceA, tenant.TenantId);
            if (seenOnA != ModuleAccess.ReadOnly)
                await Task.Delay(100);
        }

        Assert.Equal(ModuleAccess.ReadOnly, seenOnA);
        if (assertStaleControl)
            Assert.Equal(ModuleAccess.Enabled, await AccessAsync(_factory, tenant.TenantId));
    }

    private static async Task<ModuleAccess> AccessAsync(WebApplicationFactory<Program> host, Guid tenantId)
    {
        using var scope = host.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantModuleAccess>().GetAccessAsync(tenantId, ModuleNames.HospitalBookings, CancellationToken.None);
    }

    private static async Task<string> BodyAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    // Links the billing caches of the test hosts that join it, like Redis pub/sub links API instances.
    public sealed class EvictionNetwork
    {
        private readonly ConcurrentDictionary<NetworkEvictionBus, IServiceProvider> _members = new();

        public void Join(NetworkEvictionBus bus, IServiceProvider services) => _members[bus] = services;

        public void Deliver(NetworkEvictionBus from, BillingCacheEviction eviction)
        {
            foreach (var (bus, services) in _members)
            {
                if (!ReferenceEquals(bus, from))
                    services.GetRequiredService<BillingCache>().Apply(eviction);
            }
        }
    }

    public sealed class NetworkEvictionBus : IBillingCacheEvictionBus
    {
        private readonly EvictionNetwork _network;

        public NetworkEvictionBus(EvictionNetwork network, IServiceProvider services)
        {
            _network = network;
            network.Join(this, services);
        }

        public void Publish(BillingCacheEviction eviction) => _network.Deliver(this, eviction);
    }

    private sealed class CaptureProcessor(ConcurrentQueue<Activity> spans) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data) => spans.Enqueue(data);
    }

    private sealed class UnavailableStorage : IFileStorageService
    {
        public Task<PresignedRequest> CreateUploadUrlAsync(string objectKey, string contentType, long maxSizeBytes, TimeSpan lifetime, CancellationToken ct = default)
            => throw Unavailable();

        public Task<PresignedRequest> CreateDownloadUrlAsync(string objectKey, string contentType, string downloadFileName, bool inline, TimeSpan lifetime, CancellationToken ct = default)
            => throw Unavailable();

        public Task<StoredObjectInfo?> GetInfoAsync(string objectKey, CancellationToken ct = default) => throw Unavailable();

        public Task<Stream?> OpenReadAsync(string objectKey, CancellationToken ct = default) => throw Unavailable();

        public Task WriteAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default) => throw Unavailable();

        public Task CopyAsync(string sourceKey, string destinationKey, CancellationToken ct = default) => throw Unavailable();

        public Task DeleteAsync(string objectKey, CancellationToken ct = default) => throw Unavailable();

        private static StorageUnavailableException Unavailable() => new("Storage is down in this test.");
    }
}
