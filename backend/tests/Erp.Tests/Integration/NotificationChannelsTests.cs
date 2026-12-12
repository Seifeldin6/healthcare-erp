using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Erp.Api;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Notifications;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class NotificationChannelsTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public NotificationChannelsTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ExternalChannels_UseGenericTemplates_NeverTheInAppText_AndRespectPreferences()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var user = await UserAsync(patient.UserId);
        var log = _factory.Services.GetRequiredService<DevelopmentDeliveryLog>();

        // A sensitive type: generic Arabic email (the default language), no SMS, push skipped without a token
        var first = await DispatchAndDrainAsync(_factory.Services, patient.UserId, "BOOKING_CONFIRMED", "Visit with Dr Secret", "Diagnosis is secret");
        var email = Assert.Single(log.Snapshot(), d => d.Channel == NotificationChannel.Email && d.Target == user.Email);
        Assert.DoesNotContain("Secret", email.Text + email.Subject, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(user.FullName, email.Text);
        Assert.Contains("إشعار", email.Subject);
        var deliveries = await DeliveriesAsync(first);
        Assert.Equal(DeliveryStatus.Sent, deliveries.Single(d => d.Channel == NotificationChannel.Email).Status);
        Assert.Equal("NO_PUSH_TOKEN", deliveries.Single(d => d.Channel == NotificationChannel.Push).LastErrorCode);
        Assert.DoesNotContain(deliveries, d => d.Channel is NotificationChannel.Sms or NotificationChannel.WhatsApp);

        var defaults = await GetPreferencesAsync(patient.Client);
        Assert.Equal("ar", defaults.PreferredLocale);
        Assert.True(defaults.Categories.Single(c => c.Category == "Security").Mandatory);
        Assert.False(defaults.Categories.Single(c => c.Category == "Bookings").Channels.Single(c => c.Channel == "Sms").Enabled);
        Assert.True(defaults.Categories.Single(c => c.Category == "Bookings").Channels.Single(c => c.Channel == "Email").Enabled);

        // Mandatory categories keep push and email; other categories can be switched off, per channel, and the language changes
        await ScenarioHelper.AssertErrorAsync(await PutPreferencesAsync(patient.Client, null, new NotificationChannelEndpoints.PreferenceItem("Security", NotificationChannel.Push, false)),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await PutPreferencesAsync(patient.Client, "fr"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await PutPreferencesAsync(patient.Client, null, new NotificationChannelEndpoints.PreferenceItem("Nonsense", NotificationChannel.Push, false)),
            HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Equal(HttpStatusCode.OK, (await PutPreferencesAsync(patient.Client, "en",
            new NotificationChannelEndpoints.PreferenceItem("Bookings", NotificationChannel.Email, false),
            new NotificationChannelEndpoints.PreferenceItem("Bookings", NotificationChannel.Sms, true),
            new NotificationChannelEndpoints.PreferenceItem("Subscription", NotificationChannel.Sms, true))).StatusCode);

        var second = await DispatchAndDrainAsync(_factory.Services, patient.UserId, "BOOKING_CONFIRMED", "Visit", "Visit");
        var secondDeliveries = await DeliveriesAsync(second);
        Assert.DoesNotContain(secondDeliveries, d => d.Channel == NotificationChannel.Email);
        Assert.DoesNotContain(secondDeliveries, d => d.Channel == NotificationChannel.Sms);

        // A non-sensitive type reaches SMS when the user opted in, in the user's language
        var third = await DispatchAndDrainAsync(_factory.Services, patient.UserId, "SUBSCRIPTION_UPDATED", "Plan changed", "Your plan changed to Gold");
        var sms = Assert.Single(log.Snapshot(), d => d.Channel == NotificationChannel.Sms && d.Target == user.PhoneNumber);
        Assert.DoesNotContain("Gold", sms.Text);
        Assert.Contains("new notification", sms.Text);
        Assert.Equal(DeliveryStatus.Sent, (await DeliveriesAsync(third)).Single(d => d.Channel == NotificationChannel.Sms).Status);
    }

    [Fact]
    public async Task PushDelivery_CarriesOnlyAGenericTitleTheTypeAndTheId_AndTokensFollowTheSignedInUser()
    {
        var s = new ScenarioHelper(_factory);
        var first = await s.RegisterPatientAsync();
        var second = await s.RegisterPatientAsync();
        var log = _factory.Services.GetRequiredService<DevelopmentDeliveryLog>();
        var token = $"fcm-{Guid.NewGuid():N}-token";

        await ScenarioHelper.AssertErrorAsync(await PostPushTokenAsync(first.Client, "short"), HttpStatusCode.BadRequest, "PUSH_TOKEN_INVALID");
        await ScenarioHelper.AssertErrorAsync(await PostPushTokenAsync(first.Client, "has white space in it 1234"), HttpStatusCode.BadRequest, "PUSH_TOKEN_INVALID");
        var registered = await PostPushTokenAsync(first.Client, token);
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
        var tokenId = (await registered.Content.ReadFromJsonAsync<NotificationChannelEndpoints.PushTokenResponse>(TestAuthHelper.JsonOptions))!.Id;

        var notification = await DispatchAndDrainAsync(_factory.Services, first.UserId, "BOOKING_CONFIRMED", "Visit with Dr Secret", "Diagnosis is secret");
        var push = Assert.Single(log.Snapshot(), d => d.Channel == NotificationChannel.Push && d.Target == token);
        Assert.Equal("New notification", push.Text);
        Assert.Equal("BOOKING_CONFIRMED", push.NotificationType);
        Assert.Equal(notification.Single(), push.NotificationId);
        Assert.Equal(DeliveryStatus.Sent, (await DeliveriesAsync(notification)).Single(d => d.Channel == NotificationChannel.Push).Status);

        // Another user cannot remove the token; signing in on the same device moves it to the new user
        await ScenarioHelper.AssertErrorAsync(await second.Client.DeleteAsync($"/api/core/me/push-tokens/{tokenId}"), HttpStatusCode.NotFound, "PUSH_TOKEN_NOT_FOUND");
        var moved = await PostPushTokenAsync(second.Client, token);
        Assert.Equal(tokenId, (await moved.Content.ReadFromJsonAsync<NotificationChannelEndpoints.PushTokenResponse>(TestAuthHelper.JsonOptions))!.Id);

        var toFirst = await DispatchAndDrainAsync(_factory.Services, first.UserId, "BOOKING_CONFIRMED", "x", "x");
        Assert.Equal("NO_PUSH_TOKEN", (await DeliveriesAsync(toFirst)).Single(d => d.Channel == NotificationChannel.Push).LastErrorCode);
        var toSecond = await DispatchAndDrainAsync(_factory.Services, second.UserId, "BOOKING_CONFIRMED", "x", "x");
        Assert.Equal(DeliveryStatus.Sent, (await DeliveriesAsync(toSecond)).Single(d => d.Channel == NotificationChannel.Push).Status);

        // Logging out with the push token removes it
        var login = await TestAuthHelper.LoginAsync(s.Root, (await UserAsync(second.UserId)).Email);
        var authed = TestAuthHelper.CreateAuthenticatedClient(_factory, login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await authed.PostAsJsonAsync("/api/core/auth/logout", new AuthEndpoints.LogoutRequest(login.RefreshToken, token), TestAuthHelper.JsonOptions)).StatusCode);
        var afterLogout = await DispatchAndDrainAsync(_factory.Services, second.UserId, "BOOKING_CONFIRMED", "x", "x");
        Assert.Equal("NO_PUSH_TOKEN", (await DeliveriesAsync(afterLogout)).Single(d => d.Channel == NotificationChannel.Push).LastErrorCode);

        // Removing one's own token works once
        var own = await PostPushTokenAsync(first.Client, $"fcm-{Guid.NewGuid():N}-other");
        var ownId = (await own.Content.ReadFromJsonAsync<NotificationChannelEndpoints.PushTokenResponse>(TestAuthHelper.JsonOptions))!.Id;
        Assert.Equal(HttpStatusCode.OK, (await first.Client.DeleteAsync($"/api/core/me/push-tokens/{ownId}")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await first.Client.DeleteAsync($"/api/core/me/push-tokens/{ownId}"), HttpStatusCode.NotFound, "PUSH_TOKEN_NOT_FOUND");
    }

    [Fact]
    public async Task FailedDeliveries_RetryWithBackoff_ThenFail_AndAnInvalidTargetFailsAtOnce()
    {
        var scripted = new ScriptedEmailSender();
        await using var host = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Notifications:MaxAttempts"] = "3",
                ["Notifications:BaseRetryDelaySeconds"] = "60"
            }));
            builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(scripted));
        });
        _ = host.CreateClient();
        var s = new ScenarioHelper(_factory);

        var flaky = await s.RegisterPatientAsync();
        var broken = await s.RegisterPatientAsync();
        var invalid = await s.RegisterPatientAsync();
        scripted.Script[(await UserAsync(flaky.UserId)).Email] = new Queue<DeliveryResult>([DeliveryResult.Failed("SMTP_UNAVAILABLE", true), DeliveryResult.Failed("SMTP_UNAVAILABLE", true), DeliveryResult.Sent("m-1")]);
        scripted.Script[(await UserAsync(broken.UserId)).Email] = new Queue<DeliveryResult>([DeliveryResult.Failed("SMTP_UNAVAILABLE", true), DeliveryResult.Failed("SMTP_UNAVAILABLE", true), DeliveryResult.Failed("SMTP_UNAVAILABLE", true)]);
        scripted.Script[(await UserAsync(invalid.UserId)).Email] = new Queue<DeliveryResult>([DeliveryResult.Invalid("EMAIL_RECIPIENT_REFUSED")]);

        var flakyId = (await DispatchAndDrainAsync(host.Services, flaky.UserId, "BOOKING_CONFIRMED", "x", "x")).Single();
        var brokenId = (await DispatchAndDrainAsync(host.Services, broken.UserId, "BOOKING_CONFIRMED", "x", "x")).Single();
        var invalidId = (await DispatchAndDrainAsync(host.Services, invalid.UserId, "BOOKING_CONFIRMED", "x", "x")).Single();

        var firstPass = (await DeliveriesAsync([flakyId])).Single(d => d.Channel == NotificationChannel.Email);
        Assert.Equal(DeliveryStatus.Queued, firstPass.Status);
        Assert.Equal(1, firstPass.Attempts);
        Assert.Equal("SMTP_UNAVAILABLE", firstPass.LastErrorCode);
        Assert.True(firstPass.NextAttemptAtUtc > DateTimeOffset.UtcNow.AddSeconds(30));
        Assert.Equal(DeliveryStatus.Failed, (await DeliveriesAsync([invalidId])).Single(d => d.Channel == NotificationChannel.Email).Status);

        // Not due yet: another pass sends nothing for it. Then both flaky deliveries become due.
        await DrainAsync(host.Services);
        Assert.Equal(1, (await DeliveriesAsync([flakyId])).Single(d => d.Channel == NotificationChannel.Email).Attempts);
        for (var round = 0; round < 2; round++)
        {
            await MakeDueAsync([flakyId, brokenId]);
            await DrainAsync(host.Services);
        }

        var sent = (await DeliveriesAsync([flakyId])).Single(d => d.Channel == NotificationChannel.Email);
        Assert.Equal(DeliveryStatus.Sent, sent.Status);
        Assert.Equal(3, sent.Attempts);
        Assert.Equal("m-1", sent.ProviderMessageId);

        var failed = (await DeliveriesAsync([brokenId])).Single(d => d.Channel == NotificationChannel.Email);
        Assert.Equal(DeliveryStatus.Failed, failed.Status);
        Assert.Equal(3, failed.Attempts);
        Assert.Equal("SMTP_UNAVAILABLE", failed.LastErrorCode);
    }

    [Fact]
    public async Task DisabledChannel_CreatesNoDeliveryRows_AndProvidersAreValidatedAtStartup()
    {
        await using var emailOff = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["Notifications:Channels:Email:Provider"] = "Disabled" })));
        _ = emailOff.CreateClient();
        var patient = await new ScenarioHelper(_factory).RegisterPatientAsync();

        var notification = await DispatchAndDrainAsync(emailOff.Services, patient.UserId, "BOOKING_CONFIRMED", "x", "x");
        var deliveries = await DeliveriesAsync(notification);
        Assert.DoesNotContain(deliveries, d => d.Channel == NotificationChannel.Email);
        Assert.Contains(deliveries, d => d.Channel == NotificationChannel.Push);
        Assert.IsType<DisabledChannelSender>(emailOff.Services.GetRequiredService<IEmailSender>());

        // Development adapters are refused outside Development; a real provider needs its settings; unset means Disabled
        var ex = Assert.ThrowsAny<Exception>(() => Production(new Dictionary<string, string?> { ["Notifications:Channels:Push:Provider"] = "Development" }).CreateClient());
        Assert.Contains("allowed only in Development", Flatten(ex));
        ex = Assert.ThrowsAny<Exception>(() => Production(new Dictionary<string, string?> { ["Notifications:Channels:Push:Provider"] = "Fcm" }).CreateClient());
        Assert.Contains("Notifications:Fcm:ProjectId", Flatten(ex));
        ex = Assert.ThrowsAny<Exception>(() => Production(new Dictionary<string, string?> { ["Notifications:Channels:Email:Provider"] = "Smtp" }).CreateClient());
        Assert.Contains("Notifications:Smtp:Host", Flatten(ex));
        ex = Assert.ThrowsAny<Exception>(() => Production(new Dictionary<string, string?> { ["Notifications:Channels:Sms:Provider"] = "Twilio" }).CreateClient());
        Assert.Contains("must be one of", Flatten(ex));

        await using var unset = Production(new Dictionary<string, string?>());
        Assert.Equal(HttpStatusCode.OK, (await unset.CreateClient().GetAsync("/health")).StatusCode);
        foreach (var sender in new object[]
                 {
                     unset.Services.GetRequiredService<IPushNotificationSender>(), unset.Services.GetRequiredService<IEmailSender>(),
                     unset.Services.GetRequiredService<ISmsSender>(), unset.Services.GetRequiredService<IWhatsAppSender>()
                 })
            Assert.IsType<DisabledChannelSender>(sender);

        await using var real = Production(new Dictionary<string, string?>
        {
            ["Notifications:Channels:Push:Provider"] = "Fcm",
            ["Notifications:Fcm:ProjectId"] = "demo-project",
            ["Notifications:Fcm:ServiceAccountJson"] = "{}",
            ["Notifications:Channels:Email:Provider"] = "Smtp",
            ["Notifications:Smtp:Host"] = "mail.example.test",
            ["Notifications:Smtp:FromAddress"] = "noreply@example.test"
        });
        Assert.Equal(HttpStatusCode.OK, (await real.CreateClient().GetAsync("/health")).StatusCode);
        Assert.IsType<FcmPushNotificationSender>(real.Services.GetRequiredService<IPushNotificationSender>());
        Assert.IsType<SmtpEmailSender>(real.Services.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public async Task Templates_AreEditedBySuperAdminOnly_WithVersionsAuditAndNoClinicalPlaceholders()
    {
        var s = new ScenarioHelper(_factory);
        var tenant = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");

        var list = await sa.GetFromJsonAsync<PagedResult<NotificationChannelEndpoints.TemplateResponse>>("/api/admin/notifications/templates?notificationType=DEFAULT&pageSize=50", TestAuthHelper.JsonOptions);
        Assert.Equal(6, list!.Items.Count(t => t.IsActive));
        Assert.All(list.Items, t => Assert.Empty(NotificationTemplateRules.UnknownPlaceholders(t.Body)));
        var whatsAppEn = list.Items.Single(t => t.Channel == "WhatsApp" && t.Locale == "en" && t.IsActive);

        foreach (var client in new[] { tenant.TenantAdmin.Client, tenant.Doctor.Client, patient.Client })
        {
            await ScenarioHelper.AssertErrorAsync(await client.GetAsync("/api/admin/notifications/templates"), HttpStatusCode.Forbidden, "FORBIDDEN");
            await ScenarioHelper.AssertErrorAsync(await client.PutAsJsonAsync($"/api/admin/notifications/templates/{whatsAppEn.Id}",
                new NotificationChannelEndpoints.UpdateTemplateRequest(null, "Hello"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
            await ScenarioHelper.AssertErrorAsync(await client.GetAsync("/api/admin/notifications/deliveries/summary"), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        // Templates never carry clinical data: unknown placeholders are refused, and only email has a subject
        await ScenarioHelper.AssertErrorAsync(await sa.PutAsJsonAsync($"/api/admin/notifications/templates/{whatsAppEn.Id}",
            new NotificationChannelEndpoints.UpdateTemplateRequest(null, "Your diagnosis is {{diagnosis}}"), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.PutAsJsonAsync($"/api/admin/notifications/templates/{whatsAppEn.Id}",
            new NotificationChannelEndpoints.UpdateTemplateRequest("Subject", "Hello {{fullName}}"), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.PutAsJsonAsync($"/api/admin/notifications/templates/{Guid.NewGuid()}",
            new NotificationChannelEndpoints.UpdateTemplateRequest(null, "Hello"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "NOTIFICATION_TEMPLATE_NOT_FOUND");

        var updated = await sa.PutAsJsonAsync($"/api/admin/notifications/templates/{whatsAppEn.Id}",
            new NotificationChannelEndpoints.UpdateTemplateRequest(null, "Hi {{fullName}}, news in {{appName}}."), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var next = (await updated.Content.ReadFromJsonAsync<NotificationChannelEndpoints.TemplateResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(whatsAppEn.Version + 1, next.Version);
        Assert.True(next.IsActive);

        var history = await sa.GetFromJsonAsync<PagedResult<NotificationChannelEndpoints.TemplateResponse>>(
            "/api/admin/notifications/templates?notificationType=DEFAULT&channel=WhatsApp&locale=en&includeHistory=true", TestAuthHelper.JsonOptions);
        Assert.Single(history!.Items, t => t.IsActive);
        Assert.Contains(history.Items, t => t.Id == whatsAppEn.Id && !t.IsActive);

        // A template for one type wins over the default, and a duplicate or unknown type is refused
        var create = new NotificationChannelEndpoints.CreateTemplateRequest("SUBSCRIPTION_RENEWAL_DUE", NotificationChannel.Email, "en", "Renewal due in {{appName}}", "Dear {{fullName}}, your subscription is due for renewal.");
        var created = await sa.PostAsJsonAsync("/api/admin/notifications/templates", create, TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync("/api/admin/notifications/templates", create, TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "DUPLICATE_RESOURCE");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync("/api/admin/notifications/templates",
            create with { NotificationType = "MADE_UP_TYPE" }, TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync("/api/admin/notifications/templates",
            create with { Channel = NotificationChannel.Push }, TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        await PutPreferencesAsync(patient.Client, "en");
        await DispatchAndDrainAsync(_factory.Services, patient.UserId, "SUBSCRIPTION_RENEWAL_DUE", "Renewal", "Renewal due");
        var patientEmail = (await UserAsync(patient.UserId)).Email;
        var email = _factory.Services.GetRequiredService<DevelopmentDeliveryLog>().Snapshot()
            .Single(d => d.Channel == NotificationChannel.Email && d.Target == patientEmail);
        Assert.Equal("Renewal due in Healthcare ERP", email.Subject);
        Assert.StartsWith("Dear ", email.Text);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.ActionType == AuditActionType.ChangeNotificationTemplate && a.EntityId == next.Id.ToString() && a.UserId != null));
    }

    [Fact]
    public async Task DeliverySummary_ShowsCountsPerChannelAndStatus_WithoutRecipientsOrContent()
    {
        var s = new ScenarioHelper(_factory);
        var patient = await s.RegisterPatientAsync();
        var sa = await s.LoginAsync("superadmin@erp.local");
        await DispatchAndDrainAsync(_factory.Services, patient.UserId, "BOOKING_CONFIRMED", "Visit with Dr Secret", "Diagnosis is secret");

        var raw = await sa.GetStringAsync("/api/admin/notifications/deliveries/summary");
        var user = await UserAsync(patient.UserId);
        Assert.DoesNotContain(user.Email, raw);
        Assert.DoesNotContain("secret", raw, StringComparison.OrdinalIgnoreCase);

        var summary = JsonSerializer.Deserialize<NotificationChannelEndpoints.DeliverySummaryResponse>(raw, TestAuthHelper.JsonOptions)!;
        Assert.Equal(4, summary.Channels.Count);
        Assert.All(summary.Channels, c => Assert.Equal(5, c.Statuses.Count));
        Assert.Equal("Development", summary.Channels.Single(c => c.Channel == "Email").Provider);
        Assert.True(summary.Channels.Single(c => c.Channel == "Email").Statuses.Single(x => x.Status == "Sent").Count >= 1);

        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync("/api/admin/notifications/deliveries/summary?from=2026-01-01T00:00:00Z&to=2024-01-01T00:00:00Z"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
    }

    [Fact]
    public async Task Fcm_SendsAGenericMessage_AndClassifiesProviderAnswers()
    {
        using var rsa = RSA.Create(2048);
        var account = JsonSerializer.Serialize(new { client_email = "svc@demo.iam.example", private_key = rsa.ExportPkcs8PrivateKeyPem(), token_uri = "https://auth.test/token" });
        var handler = new StubFcmHandler();
        var sender = new FcmPushNotificationSender(
            new HttpClient(handler),
            Options.Create(new NotificationOptions { Fcm = new FcmOptions { ProjectId = "demo", ServiceAccountJson = account, ApiBaseUrl = "https://fcm.test" } }),
            NullLogger<FcmPushNotificationSender>.Instance);
        var id = Guid.NewGuid();

        var ok = await sender.SendAsync(new PushTarget("Android", "device-token-123456"), "New notification", "BOOKING_CONFIRMED", id);
        Assert.True(ok.Success);
        Assert.Equal("projects/demo/messages/1", ok.ProviderMessageId);
        using (var body = JsonDocument.Parse(handler.LastMessageBody!))
        {
            var message = body.RootElement.GetProperty("message");
            Assert.Equal("device-token-123456", message.GetProperty("token").GetString());
            Assert.Equal("New notification", message.GetProperty("notification").GetProperty("title").GetString());
            Assert.Equal("BOOKING_CONFIRMED", message.GetProperty("data").GetProperty("type").GetString());
            Assert.Equal(id.ToString(), message.GetProperty("data").GetProperty("notificationId").GetString());
            Assert.Equal(2, message.GetProperty("data").EnumerateObject().Count());
            Assert.False(message.GetProperty("notification").TryGetProperty("body", out _));
        }

        Assert.Equal("Bearer fake-access-token", handler.LastAuthorization);
        Assert.Equal(1, handler.TokenRequests);

        handler.MessageAnswer = (HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND"}}""");
        var unregistered = await sender.SendAsync(new PushTarget("Android", "device-token-123456"), "t", "X", id);
        Assert.True(unregistered.InvalidTarget);
        Assert.False(unregistered.Retryable);

        handler.MessageAnswer = (HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT"}}""");
        Assert.True((await sender.SendAsync(new PushTarget("iOS", "x"), "t", "X", id)).InvalidTarget);

        handler.MessageAnswer = (HttpStatusCode.ServiceUnavailable, "{}");
        var unavailable = await sender.SendAsync(new PushTarget("Android", "device-token-123456"), "t", "X", id);
        Assert.True(unavailable.Retryable);
        Assert.False(unavailable.InvalidTarget);

        handler.MessageAnswer = (HttpStatusCode.TooManyRequests, "{}");
        Assert.True((await sender.SendAsync(new PushTarget("Android", "device-token-123456"), "t", "X", id)).Retryable);

        handler.MessageAnswer = (HttpStatusCode.Forbidden, "{}");
        var denied = await sender.SendAsync(new PushTarget("Android", "device-token-123456"), "t", "X", id);
        Assert.Equal("PROVIDER_AUTH", denied.ErrorCode);
        Assert.True(denied.Retryable);

        // An authentication failure drops the cached access token, so the next send signs in again
        handler.MessageAnswer = (HttpStatusCode.OK, """{"name":"projects/demo/messages/2"}""");
        Assert.True((await sender.SendAsync(new PushTarget("Android", "device-token-123456"), "t", "X", id)).Success);
        Assert.Equal(2, handler.TokenRequests);
    }

    private WebApplicationFactory<Program> Production(Dictionary<string, string?> extra)
        => _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            var settings = new Dictionary<string, string?> { ["Jwt:Key"] = _factory.JwtKey };
            foreach (var (key, value) in extra)
                settings[key] = value;
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
        });

    private static string Flatten(Exception ex)
    {
        var messages = new List<string>();
        for (var current = ex; current is not null; current = current.InnerException!)
        {
            messages.Add(current.Message);
            if (current.InnerException is null)
                break;
        }

        return string.Join(" | ", messages);
    }

    private async Task<List<Guid>> DispatchAndDrainAsync(IServiceProvider services, Guid userId, string type, string title, string message)
    {
        using (var scope = services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DispatchAsync(userId, type, title, message);

        await DrainAsync(services);
        using var readScope = _factory.Services.CreateScope();
        var id = await readScope.ServiceProvider.GetRequiredService<CoreDbContext>().Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == userId && n.Type == type)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Select(n => n.Id)
            .FirstAsync();
        return [id];
    }

    private static async Task DrainAsync(IServiceProvider services)
    {
        var runner = services.GetRequiredService<NotificationDeliveryRunner>();
        while (await runner.RunOnceAsync(CancellationToken.None) > 0)
        {
        }
    }

    private async Task<List<NotificationDelivery>> DeliveriesAsync(IReadOnlyCollection<Guid> notificationIds)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CoreDbContext>().NotificationDeliveries.AsNoTracking()
            .Where(d => notificationIds.Contains(d.NotificationId))
            .ToListAsync();
    }

    private async Task MakeDueAsync(IReadOnlyCollection<Guid> notificationIds)
    {
        using var scope = _factory.Services.CreateScope();
        var past = DateTimeOffset.UtcNow.AddSeconds(-5);
        await scope.ServiceProvider.GetRequiredService<CoreDbContext>().NotificationDeliveries
            .Where(d => notificationIds.Contains(d.NotificationId) && d.Status == DeliveryStatus.Queued)
            .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.NextAttemptAtUtc, past));
    }

    private async Task<(string Email, string PhoneNumber, string FullName)> UserAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<CoreDbContext>().Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Email, u.PhoneNumber, u.FullName })
            .SingleAsync();
        return (user.Email, user.PhoneNumber, user.FullName);
    }

    private static Task<HttpResponseMessage> PostPushTokenAsync(HttpClient client, string token)
        => client.PostAsJsonAsync("/api/core/me/push-tokens", new NotificationChannelEndpoints.RegisterPushTokenRequest(PushPlatform.Android, token, "1.0.0"), TestAuthHelper.JsonOptions);

    private static Task<HttpResponseMessage> PutPreferencesAsync(HttpClient client, string? locale, params NotificationChannelEndpoints.PreferenceItem[] items)
        => client.PutAsJsonAsync("/api/core/me/notification-preferences", new NotificationChannelEndpoints.UpdatePreferencesRequest(locale, items.ToList()), TestAuthHelper.JsonOptions);

    private static async Task<NotificationChannelEndpoints.PreferencesResponse> GetPreferencesAsync(HttpClient client)
        => (await client.GetFromJsonAsync<NotificationChannelEndpoints.PreferencesResponse>("/api/core/me/notification-preferences", TestAuthHelper.JsonOptions))!;

    private sealed class ScriptedEmailSender : IEmailSender
    {
        public Dictionary<string, Queue<DeliveryResult>> Script { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<DeliveryResult> SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            lock (Script)
            {
                return Task.FromResult(Script.TryGetValue(message.ToAddress, out var queue) && queue.Count > 0
                    ? queue.Dequeue()
                    : DeliveryResult.Sent("scripted-default"));
            }
        }
    }

    private sealed class StubFcmHandler : HttpMessageHandler
    {
        public (HttpStatusCode Status, string Body) MessageAnswer { get; set; } = (HttpStatusCode.OK, """{"name":"projects/demo/messages/1"}""");
        public string? LastMessageBody { get; private set; }
        public string? LastAuthorization { get; private set; }
        public int TokenRequests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "auth.test")
            {
                TokenRequests++;
                var form = await request.Content!.ReadAsStringAsync(cancellationToken);
                Assert.Contains("grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Ajwt-bearer", form);
                return Json(HttpStatusCode.OK, """{"access_token":"fake-access-token","expires_in":3600}""");
            }

            Assert.Equal("https://fcm.test/v1/projects/demo/messages:send", request.RequestUri.ToString());
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastMessageBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return Json(MessageAnswer.Status, MessageAnswer.Body);
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body)
            => new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
    }
}
