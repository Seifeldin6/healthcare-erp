using System.Collections.Concurrent;
using System.Diagnostics;
using Erp.Api;
using Erp.Modules.Accounting;
using Erp.Modules.Consultations;
using Erp.Modules.Core;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Hubs;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Notifications;
using Erp.Modules.HospitalBookings;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.Inpatient;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Messaging;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Erp.Tests.Integration;

// Audit entries through the outbox, outbox and inbox retention, dead letters for events without a handler, pushes only
// after an inbox handler commits, and lease-guarded outbox marks with several dispatchers.
[Collection("IntegrationTests")]
public class MessagingReliabilityTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public MessagingReliabilityTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    public sealed record ProbeEvent(int DelayMs) : IntegrationEvent;

    public sealed record UnhandledProbeEvent(string Note) : IntegrationEvent;

    public sealed class ProbeState
    {
        public ConcurrentDictionary<Guid, int> Effects { get; } = new();
    }

    // The effect runs through the inbox, so it is counted once per event however often the event is delivered.
    public sealed class ProbeHandler(HospitalBookingsDbContext db, ProbeState state) : INotificationHandler<ProbeEvent>
    {
        public Task Handle(ProbeEvent notification, CancellationToken cancellationToken)
            => db.HandleOnceAsync(notification, nameof(ProbeHandler), async token =>
            {
                state.Effects.AddOrUpdate(notification.EventId, 1, (_, count) => count + 1);
                await Task.Delay(notification.DelayMs, token);
            }, cancellationToken);
    }

    [Fact]
    public async Task AuditEntry_StagedWithTheChange_IsWrittenOnceByCore_WithTheTimeOfTheChange()
    {
        var entityId = Guid.NewGuid().ToString();
        DateTimeOffset stagedAt;
        using (IntegrationEventCollector.BeginScope())
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
                stagedAt = DateTimeOffset.UtcNow;
                db.AddAuditEntry(Guid.NewGuid(), Guid.NewGuid(), ModuleNames.HospitalBookings, "Probe", entityId, nameof(AuditActionType.WalkInFeeOverride),
                    "{\"ListedFee\":100}", "{\"Fee\":80}", "Desk discount");
                await db.SaveChangesAsync();
            }

            await _factory.Services.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var entry = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == entityId);
            Assert.Equal(AuditActionType.WalkInFeeOverride, entry.ActionType);
            Assert.Equal(ModuleNames.HospitalBookings, entry.ModuleName);
            Assert.Equal("Desk discount", entry.Reason);
            Assert.True((entry.OccurredAtUtc - stagedAt).Duration() < TimeSpan.FromSeconds(5));
        }

        // A redelivery of the same message writes nothing new.
        var message = await FindAuditMessageAsync(entityId);
        Assert.Equal(OutboxMessageStatus.Processed, message.Status);
        await MakePendingAsync(message.Id);
        await _factory.Services.GetRequiredService<IIntegrationEventDispatcher>().DispatchDueAsync(CancellationToken.None);

        using (var scope = _factory.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<CoreDbContext>().AuditLogs.AsNoTracking().CountAsync(a => a.EntityId == entityId));
    }

    [Fact]
    public async Task AuditEntry_OfARolledBackChange_IsNeverWritten()
    {
        var entityId = Guid.NewGuid().ToString();
        using (IntegrationEventCollector.BeginScope())
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
                await using var tx = await db.Database.BeginTransactionAsync();
                db.AddAuditEntry(Guid.NewGuid(), Guid.NewGuid(), ModuleNames.HospitalBookings, "Probe", entityId, nameof(AuditActionType.ChangePrice));
                await db.SaveChangesAsync();
                await tx.RollbackAsync();
            }

            await _factory.Services.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(CancellationToken.None);
        }

        Assert.Empty(await AuditMessagesAsync(entityId));
        using var check = _factory.Services.CreateScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<CoreDbContext>().AuditLogs.AsNoTracking().AnyAsync(a => a.EntityId == entityId));
    }

    [Fact]
    public void EveryIntegrationEventType_HasAtLeastOneRegisteredHandler()
    {
        var assemblies = new[]
        {
            typeof(IntegrationEvent).Assembly, typeof(CoreModule).Assembly, typeof(HospitalBookingsModule).Assembly,
            typeof(ConsultationsModule).Assembly, typeof(InpatientModule).Assembly, typeof(AccountingModule).Assembly
        };
        var eventTypes = assemblies.SelectMany(a => a.GetTypes())
            .Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(IntegrationEvent)))
            .ToList();
        Assert.NotEmpty(eventTypes);

        using var scope = _factory.Services.CreateScope();
        var unhandled = eventTypes
            .Where(t => !scope.ServiceProvider.GetServices(typeof(INotificationHandler<>).MakeGenericType(t)).Any())
            .Select(t => t.Name)
            .ToList();
        Assert.Empty(unhandled);
    }

    [Fact]
    public async Task EventWithoutHandler_IsDeadLetteredAtOnce_NeverMarkedProcessed()
    {
        var probe = new UnhandledProbeEvent("nobody listens");
        using (IntegrationEventCollector.BeginScope())
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
                db.AddIntegrationEvent(probe);
                await db.SaveChangesAsync();
            }

            await _factory.Services.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(CancellationToken.None);
        }

        var message = await FindMessageAsync(probe.EventId);
        Assert.Equal(OutboxMessageStatus.DeadLettered, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Null(message.ProcessedAtUtc);
        Assert.NotNull(message.DeadLetteredAtUtc);
        Assert.Contains("no handler", message.LastError);
    }

    [Fact]
    public async Task Retention_DeletesOldProcessedMessagesAndInboxRecordsInBatches_AndKeepsDeadLettersAndTheirInbox()
    {
        await using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Outbox:RetentionBatchSize"] = "2",
                ["Outbox:ProcessedRetentionDays"] = "7",
                ["Outbox:InboxRetentionDays"] = "30"
            })));

        var now = DateTimeOffset.UtcNow;
        var oldProcessed = Enumerable.Range(0, 5).Select(_ => new UnhandledProbeEvent("old processed")).ToList();
        var recentProcessed = new UnhandledProbeEvent("recent processed");
        var oldDeadLetter = new UnhandledProbeEvent("old dead letter");
        var orphanInboxEventId = Guid.NewGuid();
        var recentInboxEventId = Guid.NewGuid();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            foreach (var e in oldProcessed.Append(recentProcessed).Append(oldDeadLetter))
                db.AddIntegrationEvent(e);
            await db.SaveChangesAsync();

            var oldIds = oldProcessed.Select(e => e.EventId).ToList();
            await db.Set<OutboxMessage>().Where(m => oldIds.Contains(m.Id)).ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, OutboxMessageStatus.Processed)
                .SetProperty(m => m.ProcessedAtUtc, now.AddDays(-10)));
            await db.Set<OutboxMessage>().Where(m => m.Id == recentProcessed.EventId).ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, OutboxMessageStatus.Processed)
                .SetProperty(m => m.ProcessedAtUtc, now.AddDays(-1)));
            await db.Set<OutboxMessage>().Where(m => m.Id == oldDeadLetter.EventId).ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, OutboxMessageStatus.DeadLettered)
                .SetProperty(m => m.DeadLetteredAtUtc, now.AddDays(-90))
                .SetProperty(m => m.OccurredAtUtc, now.AddDays(-90)));

            foreach (var e in oldProcessed)
                await InsertInboxAsync(db, e.EventId, now.AddDays(-40));
            await InsertInboxAsync(db, oldDeadLetter.EventId, now.AddDays(-40));
            await InsertInboxAsync(db, orphanInboxEventId, now.AddDays(-40));
            await InsertInboxAsync(db, recentInboxEventId, now.AddDays(-1));
        }

        var result = await factory.Services.GetRequiredService<OutboxRetention>().PurgeAsync(now, CancellationToken.None);
        Assert.True(result.OutboxMessagesDeleted >= 5);
        Assert.True(result.InboxRecordsDeleted >= 6);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            var remaining = await db.Set<OutboxMessage>().AsNoTracking().Select(m => m.Id).ToListAsync();
            Assert.DoesNotContain(remaining, id => oldProcessed.Any(e => e.EventId == id));
            Assert.Contains(recentProcessed.EventId, remaining);
            Assert.Contains(oldDeadLetter.EventId, remaining);

            var inbox = await db.Set<InboxMessage>().AsNoTracking().Select(i => i.EventId).ToListAsync();
            Assert.DoesNotContain(inbox, id => oldProcessed.Any(e => e.EventId == id));
            Assert.DoesNotContain(orphanInboxEventId, inbox);
            Assert.Contains(oldDeadLetter.EventId, inbox);
            Assert.Contains(recentInboxEventId, inbox);
        }

        // A second pass finds nothing more to delete among these rows.
        await factory.Services.GetRequiredService<OutboxRetention>().PurgeAsync(now, CancellationToken.None);
        using (var scope = factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<OutboxMessage>().AsNoTracking().AnyAsync(m => m.Id == oldDeadLetter.EventId));
    }

    [Fact]
    public async Task PushInsideAnInboxHandler_IsSentOnlyAfterCommit_AndNeverWhenTheHandlerRollsBack()
    {
        var failed = new UnhandledProbeEvent("rolled back");
        var pushed = 0;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.HandleOnceAsync(failed, "PushProbe", async _ =>
            {
                await AfterCommit.PushAsync(() => { Interlocked.Increment(ref pushed); return Task.CompletedTask; }, NullLogger.Instance);
                throw new InvalidOperationException("Later failure in the same handler.");
            }, CancellationToken.None));
        }

        Assert.Equal(0, pushed);
        Assert.False(await InboxExistsAsync(failed.EventId, "PushProbe"));

        var succeeded = new UnhandledProbeEvent("committed");
        bool? committedWhenPushed = null;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            await db.HandleOnceAsync(succeeded, "PushProbe", async _ =>
            {
                await AfterCommit.PushAsync(async () =>
                {
                    Interlocked.Increment(ref pushed);
                    committedWhenPushed = await InboxExistsAsync(succeeded.EventId, "PushProbe");
                }, NullLogger.Instance);
                Assert.Equal(0, pushed);
            }, CancellationToken.None);
        }

        Assert.Equal(1, pushed);
        Assert.True(committedWhenPushed);

        // Outside a handler a push goes out at once (the caller has already committed).
        await AfterCommit.PushAsync(() => { Interlocked.Increment(ref pushed); return Task.CompletedTask; }, NullLogger.Instance);
        Assert.Equal(2, pushed);
    }

    [Fact]
    public async Task NotificationDispatchedInARolledBackHandler_IsNeitherStoredNorPushed()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var hub = new RecordingHubContext();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var dispatcher = new NotificationDispatcher(db, hub, scope.ServiceProvider.GetRequiredService<NotificationChannelRegistry>(), NullLogger<NotificationDispatcher>.Instance);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.HandleOnceAsync(new UnhandledProbeEvent("notify then fail"), "NotifyProbe", async token =>
            {
                await dispatcher.DispatchAsync(patient.UserId, "PROBE_ROLLED_BACK", "Probe", "Probe", null, token);
                throw new InvalidOperationException("Later failure in the same handler.");
            }, CancellationToken.None));
        }

        Assert.Empty(hub.Sends);
        Assert.Equal(0, await CountNotificationsAsync(patient.UserId, "PROBE_ROLLED_BACK"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var dispatcher = new NotificationDispatcher(db, hub, scope.ServiceProvider.GetRequiredService<NotificationChannelRegistry>(), NullLogger<NotificationDispatcher>.Instance);
            await db.HandleOnceAsync(new UnhandledProbeEvent("notify"), "NotifyProbe", async token =>
            {
                await dispatcher.DispatchAsync(patient.UserId, "PROBE_COMMITTED", "Probe", "Probe", null, token);
                Assert.Empty(hub.Sends);
            }, CancellationToken.None);
        }

        var send = Assert.Single(hub.Sends);
        Assert.Equal(NotificationHub.GetUserGroup(patient.UserId), send.Group);
        Assert.Equal("ReceiveNotification", send.Method);
        Assert.Equal(1, await CountNotificationsAsync(patient.UserId, "PROBE_COMMITTED"));
    }

    [Fact]
    public async Task OutboxMarks_NeedTheCurrentLease_SoALateDispatcherNeverOverwritesTheOutcome()
    {
        var probe = new UnhandledProbeEvent("lease probe");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            db.AddIntegrationEvent(probe);
            await db.SaveChangesAsync();
        }

        var lease = TimeSpan.FromSeconds(60);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        Assert.Single(await WithStoreAsync(store => store.ClaimAsync([probe.EventId], 1, lease, first, CancellationToken.None)));

        // A claimed message is not claimed again while its lease runs.
        Assert.Empty(await WithStoreAsync(store => store.ClaimAsync([probe.EventId], 1, lease, second, CancellationToken.None)));

        // The first dispatcher's lease runs out mid-batch and a second dispatcher takes the message over.
        await ExpireLeaseAsync(probe.EventId);
        var reclaimed = Assert.Single(await WithStoreAsync(store => store.ClaimAsync([probe.EventId], 1, lease, second, CancellationToken.None)));
        Assert.Equal(2, reclaimed.Attempts);
        Assert.Equal(second, reclaimed.LockedBy);

        Assert.False(await WithStoreAsync(store => store.RenewLeaseAsync(probe.EventId, first, lease, CancellationToken.None)));
        Assert.True(await WithStoreAsync(store => store.RenewLeaseAsync(probe.EventId, second, lease, CancellationToken.None)));
        Assert.True(await WithStoreAsync(store => store.MarkProcessedAsync(probe.EventId, second, CancellationToken.None)));

        // The first dispatcher finishes late: neither a failure nor a success of its stale claim changes the outcome.
        Assert.False(await WithStoreAsync(store => store.MarkFailedAsync(probe.EventId, first, "Late failure", DateTimeOffset.UtcNow, CancellationToken.None)));
        Assert.False(await WithStoreAsync(store => store.MarkFailedAsync(probe.EventId, first, "Late failure", null, CancellationToken.None)));
        Assert.False(await WithStoreAsync(store => store.MarkProcessedAsync(probe.EventId, first, CancellationToken.None)));
        Assert.False(await WithStoreAsync(store => store.MarkFailedAsync(probe.EventId, second, "After processing", null, CancellationToken.None)));

        var message = await FindMessageAsync(probe.EventId);
        Assert.Equal(OutboxMessageStatus.Processed, message.Status);
        Assert.Null(message.LastError);
        Assert.Null(message.LockedBy);
        Assert.Null(message.DeadLetteredAtUtc);
    }

    [Fact]
    public async Task TwoDispatchers_WithLeasesShorterThanABatch_DeliverEveryMessageOnce()
    {
        var state = new ProbeState();
        await using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(state);
                services.AddTransient<INotificationHandler<ProbeEvent>, ProbeHandler>();
            });
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Outbox:LeaseSeconds"] = "1"
            }));
        });

        var probes = Enumerable.Range(0, 12).Select(_ => new ProbeEvent(250)).ToList();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>();
            foreach (var probe in probes)
                db.AddIntegrationEvent(probe);
            await db.SaveChangesAsync();
        }

        var ids = probes.Select(p => p.EventId).ToList();
        var dispatchers = Enumerable.Range(0, 2).Select(_ => new IntegrationEventDispatcher(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            factory.Services.GetRequiredService<IOptions<OutboxOptions>>(),
            NullLogger<IntegrationEventDispatcher>.Instance)).ToList();

        var clock = Stopwatch.StartNew();
        await Task.WhenAll(dispatchers.Select(async dispatcher =>
        {
            while (clock.Elapsed < TimeSpan.FromSeconds(60) && await CountOpenAsync(factory, ids) > 0)
            {
                await dispatcher.DispatchDueAsync(CancellationToken.None);
                await Task.Delay(50);
            }
        }));

        using var check = factory.Services.CreateScope();
        var messages = await check.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<OutboxMessage>().AsNoTracking()
            .Where(m => ids.Contains(m.Id)).ToListAsync();
        Assert.Equal(ids.Count, messages.Count);
        Assert.All(messages, m => Assert.Equal(OutboxMessageStatus.Processed, m.Status));
        Assert.All(messages, m => Assert.Null(m.LockedBy));
        Assert.All(ids, id => Assert.Equal(1, state.Effects.GetValueOrDefault(id)));
    }

    private async Task<T> WithStoreAsync<T>(Func<IOutboxStore, Task<T>> action)
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetServices<IOutboxStore>().Single(s => s.Module == ModuleNames.HospitalBookings);
        return await action(store);
    }

    private async Task ExpireLeaseAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<OutboxMessage>()
            .Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LockedUntilUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
    }

    private async Task MakePendingAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<OutboxMessage>()
            .Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, OutboxMessageStatus.Pending)
                .SetProperty(m => m.NextAttemptAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
    }

    private async Task<OutboxMessage> FindMessageAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == id);
    }

    private async Task<OutboxMessage> FindAuditMessageAsync(string entityId)
        => Assert.Single(await AuditMessagesAsync(entityId));

    private async Task<List<OutboxMessage>> AuditMessagesAsync(string entityId)
    {
        using var scope = _factory.Services.CreateScope();
        var candidates = await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<OutboxMessage>().AsNoTracking()
            .Where(m => m.EventType.Contains("AuditEntryRecordedIntegrationEvent"))
            .ToListAsync();
        return candidates.Where(m => m.Payload.Contains(entityId)).ToList();
    }

    private async Task<bool> InboxExistsAsync(Guid eventId, string handler)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<InboxMessage>().AsNoTracking()
            .AnyAsync(i => i.EventId == eventId && i.Handler == handler);
    }

    private async Task<int> CountNotificationsAsync(Guid userId, string type)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Notifications.AsNoTracking()
            .CountAsync(n => n.RecipientUserId == userId && n.Type == type);
    }

    private static async Task<int> CountOpenAsync(WebApplicationFactory<Program> factory, List<Guid> ids)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Set<OutboxMessage>().AsNoTracking()
            .CountAsync(m => ids.Contains(m.Id) && m.Status != OutboxMessageStatus.Processed);
    }

    private static Task InsertInboxAsync(HospitalBookingsDbContext db, Guid eventId, DateTimeOffset processedAtUtc)
    {
        var inbox = db.Model.FindEntityType(typeof(InboxMessage))!;
        var table = $"\"{inbox.GetSchema()}\".\"{inbox.GetTableName()}\"";
#pragma warning disable EF1002
        return db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO {table} (\"EventId\", \"Handler\", \"ProcessedAtUtc\") VALUES ({{0}}, {{1}}, {{2}})",
            eventId, "RetentionProbe", processedAtUtc);
#pragma warning restore EF1002
    }

    private sealed record RecordedSend(string Group, string Method);

    private sealed class RecordingHubContext : IHubContext<NotificationHub>
    {
        public ConcurrentQueue<RecordedSend> Sends { get; } = new();

        public IHubClients Clients => new RecordingClients(this);

        public IGroupManager Groups => throw new NotSupportedException();

        private sealed class RecordingClients(RecordingHubContext owner) : IHubClients
        {
            public IClientProxy All => Proxy("all");
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy("all");
            public IClientProxy Client(string connectionId) => Proxy(connectionId);
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy(string.Join(',', connectionIds));
            public IClientProxy Group(string groupName) => Proxy(groupName);
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy(groupName);
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy(string.Join(',', groupNames));
            public IClientProxy User(string userId) => Proxy(userId);
            public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy(string.Join(',', userIds));

            private RecordingProxy Proxy(string target) => new(owner, target);
        }

        private sealed class RecordingProxy(RecordingHubContext owner, string target) : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            {
                owner.Sends.Enqueue(new RecordedSend(target, method));
                return Task.CompletedTask;
            }
        }
    }
}
