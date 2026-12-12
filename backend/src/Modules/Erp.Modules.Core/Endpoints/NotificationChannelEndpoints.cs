using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Notifications;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// Push tokens, notification preferences, out-of-band text templates and delivery counts. External channels never carry
// clinical data: templates are generic text, and the platform owner sees counts only (no recipients, no content).
public static class NotificationChannelEndpoints
{
    public static IEndpointRouteBuilder MapNotificationChannelEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/core/me").RequireAuthorization();

        me.MapPost("/push-tokens", RegisterPushToken)
            .WithName("RegisterPushToken")
            .WithSummary("Registers or refreshes the caller's device push token. A token that belonged to another user moves to the caller.")
            .WithErrorCodes("PUSH_TOKEN_INVALID")
            .Produces<PushTokenResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        me.MapDelete("/push-tokens/{tokenId:guid}", RemovePushToken)
            .WithName("RemovePushToken")
            .WithSummary("Removes one of the caller's push tokens.")
            .WithErrorCodes("PUSH_TOKEN_NOT_FOUND")
            .Produces<PushTokenRemovedResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        me.MapGet("/notification-preferences", GetPreferences)
            .WithName("GetNotificationPreferences")
            .WithSummary("The caller's language and, per category, which external channels are on. Security and payment problem categories always keep push and email on.")
            .Produces<PreferencesResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        me.MapPut("/notification-preferences", UpdatePreferences)
            .WithName("UpdateNotificationPreferences")
            .WithSummary("Sets the caller's language and per-category channel choices; mandatory categories cannot switch push or email off.")
            .Produces<PreferencesResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        var admin = app.MapGroup("/api/admin/notifications").RequireAuthorization(Policies.SuperAdmin);

        admin.MapGet("/templates", ListTemplates)
            .WithName("AdminListNotificationTemplates")
            .WithSummary("Out-of-band notification templates (Arabic and English); active versions only unless includeHistory is true.")
            .Produces<PagedResult<TemplateResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        admin.MapPost("/templates", CreateTemplate)
            .WithName("AdminCreateNotificationTemplate")
            .WithSummary("Adds the first template for a notification type, channel and language (the type DEFAULT is the fallback text); audited.")
            .WithErrorCodes("DUPLICATE_RESOURCE")
            .Produces<TemplateResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        admin.MapPut("/templates/{templateId:guid}", UpdateTemplate)
            .WithName("AdminUpdateNotificationTemplate")
            .WithSummary("Publishes a new version of a template and deactivates the previous one, so earlier wording stays on record; audited. The response is the new version.")
            .WithErrorCodes("NOTIFICATION_TEMPLATE_NOT_FOUND")
            .Produces<TemplateResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        admin.MapGet("/deliveries/summary", GetDeliverySummary)
            .WithName("AdminNotificationDeliverySummary")
            .WithSummary("Delivery counts per channel and status for deliveries created in the range (default last 7 days), plus each channel's provider. No recipients and no content.")
            .WithErrorCodes("INVALID_DATE_RANGE")
            .Produces<DeliverySummaryResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> RegisterPushToken(
        RegisterPushTokenRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthorized(httpContext);

        var token = request.Token.Trim();
        if (token.Length < 16 || token.Any(char.IsWhiteSpace))
            return Results.BadRequest(ErrorResponse.BadRequest("The push token is not valid.", code: "PUSH_TOKEN_INVALID", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        for (var attempt = 0; ; attempt++)
        {
            var existing = await db.UserPushTokens.FirstOrDefaultAsync(t => t.Token == token, ct);
            if (existing is null)
            {
                existing = UserPushToken.Register(userId, request.Platform, token, request.AppVersion, now);
                db.UserPushTokens.Add(existing);
            }
            else
            {
                existing.Reassign(userId, request.Platform, request.AppVersion, now);
            }

            try
            {
                await db.SaveChangesAsync(ct);
                return Results.Ok(new PushTokenResponse(existing.Id, existing.Platform.ToString(), existing.AppVersion, existing.LastSeenAtUtc));
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Two devices registered the same new token at once; the second pass finds the first insert.
                db.ChangeTracker.Clear();
            }
        }
    }

    private static async Task<IResult> RemovePushToken(
        Guid tokenId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthorized(httpContext);

        var now = DateTimeOffset.UtcNow;
        var removed = await db.UserPushTokens
            .Where(t => t.Id == tokenId && t.UserId == userId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.RevokedAtUtc, now).SetProperty(t => t.UpdatedAt, now), ct);

        return removed == 0
            ? Results.NotFound(ErrorResponse.NotFound("The push token could not be found.", code: "PUSH_TOKEN_NOT_FOUND", traceId: httpContext.TraceIdentifier))
            : Results.Ok(new PushTokenRemovedResponse(tokenId, true));
    }

    private static async Task<IResult> GetPreferences(
        ICurrentUserService currentUser,
        CoreDbContext db,
        NotificationChannelRegistry registry,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthorized(httpContext);

        return Results.Ok(await BuildPreferencesAsync(db, registry, userId, ct));
    }

    private static async Task<IResult> UpdatePreferences(
        UpdatePreferencesRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        NotificationChannelRegistry registry,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthorized(httpContext);

        var now = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(request.PreferredLocale))
        {
            var locale = request.PreferredLocale.Trim().ToLowerInvariant();
            await db.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.PreferredLocale, locale).SetProperty(u => u.UpdatedAt, now), ct);
        }

        if (request.Preferences is { Count: > 0 })
        {
            var stored = await db.NotificationPreferences.Where(p => p.UserId == userId).ToListAsync(ct);
            foreach (var item in request.Preferences)
            {
                var row = stored.FirstOrDefault(p => p.Category == item.Category && p.Channel == item.Channel);
                if (row is null)
                {
                    row = new NotificationPreference { UserId = userId, Category = item.Category, Channel = item.Channel };
                    db.NotificationPreferences.Add(row);
                    stored.Add(row);
                }

                row.Enabled = item.Enabled;
                row.UpdatedAtUtc = now;
            }

            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(await BuildPreferencesAsync(db, registry, userId, ct));
    }

    private static async Task<PreferencesResponse> BuildPreferencesAsync(CoreDbContext db, NotificationChannelRegistry registry, Guid userId, CancellationToken ct)
    {
        var locale = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.PreferredLocale).FirstOrDefaultAsync(ct) ?? Entities.User.DefaultLocale;
        var stored = await db.NotificationPreferences.AsNoTracking().Where(p => p.UserId == userId).ToListAsync(ct);

        var categories = NotificationCategories.All.Select(category =>
        {
            var info = new NotificationTypeInfo(category, category, false);
            return new PreferenceCategory(
                category,
                NotificationCategories.IsMandatory(category),
                NotificationChannelRegistry.ExternalChannels.Select(channel => new PreferenceChannel(
                    channel.ToString(),
                    NotificationPreferencePolicy.IsEnabled(info, channel, stored),
                    registry.IsEnabled(channel))).ToList());
        }).ToList();

        return new PreferencesResponse(locale, categories);
    }

    private static async Task<IResult> ListTemplates(
        [AsParameters] OptionalPaging pagedRequest,
        string? notificationType,
        NotificationChannel? channel,
        string? locale,
        bool? includeHistory,
        CoreDbContext db,
        CancellationToken ct)
    {
        var query = db.NotificationTemplates.AsNoTracking().AsQueryable();
        if (includeHistory != true)
            query = query.Where(t => t.IsActive);
        if (!string.IsNullOrWhiteSpace(notificationType))
            query = query.Where(t => t.NotificationType == notificationType);
        if (channel.HasValue)
            query = query.Where(t => t.Channel == channel.Value);
        if (!string.IsNullOrWhiteSpace(locale))
            query = query.Where(t => t.Locale == locale);

        var result = await query
            .OrderBy(t => t.NotificationType)
            .ThenBy(t => t.Channel)
            .ThenBy(t => t.Locale)
            .ThenByDescending(t => t.Version)
            .Select(t => new TemplateResponse(t.Id, t.NotificationType, t.Channel.ToString(), t.Locale, t.Version, t.Subject, t.Body, t.IsActive, t.CreatedAt))
            .ToPagedResultAsync(pagedRequest, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateTemplate(
        CreateTemplateRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var type = request.NotificationType.Trim().ToUpperInvariant();
        if (await db.NotificationTemplates.AsNoTracking().AnyAsync(t => t.NotificationType == type && t.Channel == request.Channel && t.Locale == request.Locale && t.IsActive, ct))
            return Results.Conflict(ErrorResponse.Conflict("An active template already exists for this type, channel and language; publish a new version of it.", code: "DUPLICATE_RESOURCE", traceId: httpContext.TraceIdentifier));

        var next = (await db.NotificationTemplates.AsNoTracking()
            .Where(t => t.NotificationType == type && t.Channel == request.Channel && t.Locale == request.Locale)
            .MaxAsync(t => (int?)t.Version, ct) ?? 0) + 1;
        var template = NotificationTemplate.Create(type, request.Channel, request.Locale, next, request.Subject?.Trim(), request.Body.Trim(), currentUser.UserId);
        db.NotificationTemplates.Add(template);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, null, ModuleNames.Core, nameof(NotificationTemplate), template.Id.ToString(),
            AuditActionType.ChangeNotificationTemplate, null, JsonSerializer.Serialize(new { type, request.Channel, request.Locale, template.Version, template.Subject, template.Body })));
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/admin/notifications/templates/{template.Id}", ToResponse(template));
    }

    private static async Task<IResult> UpdateTemplate(
        Guid templateId,
        UpdateTemplateRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var current = await db.NotificationTemplates.FirstOrDefaultAsync(t => t.Id == templateId, ct);
        if (current is null)
            return Results.NotFound(ErrorResponse.NotFound("The notification template could not be found.", code: "NOTIFICATION_TEMPLATE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (current.Channel != NotificationChannel.Email && !string.IsNullOrWhiteSpace(request.Subject))
            return Results.BadRequest(ErrorResponse.BadRequest("Only email templates have a subject.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var latest = await db.NotificationTemplates
            .Where(t => t.NotificationType == current.NotificationType && t.Channel == current.Channel && t.Locale == current.Locale)
            .MaxAsync(t => t.Version, ct);

        var active = await db.NotificationTemplates
            .Where(t => t.NotificationType == current.NotificationType && t.Channel == current.Channel && t.Locale == current.Locale && t.IsActive)
            .ToListAsync(ct);
        foreach (var previous in active)
            previous.Deactivate();
        await db.SaveChangesAsync(ct);

        var next = NotificationTemplate.Create(
            current.NotificationType,
            current.Channel,
            current.Locale,
            latest + 1,
            current.Channel == NotificationChannel.Email ? (request.Subject ?? current.Subject)?.Trim() : null,
            request.Body.Trim(),
            currentUser.UserId);
        db.NotificationTemplates.Add(next);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, null, ModuleNames.Core, nameof(NotificationTemplate), next.Id.ToString(),
            AuditActionType.ChangeNotificationTemplate,
            JsonSerializer.Serialize(new { current.Version, current.Subject, current.Body }),
            JsonSerializer.Serialize(new { next.Version, next.Subject, next.Body })));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Results.Ok(ToResponse(next));
    }

    private static async Task<IResult> GetDeliverySummary(
        DateTimeOffset? from,
        DateTimeOffset? to,
        CoreDbContext db,
        NotificationChannelRegistry registry,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var end = (to ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var start = (from ?? end.AddDays(-7)).ToUniversalTime();
        if (end <= start || (end - start).TotalDays > 366)
            return Results.BadRequest(ErrorResponse.BadRequest("to must be after from, and the range is at most 366 days.", code: "INVALID_DATE_RANGE", traceId: httpContext.TraceIdentifier));

        var counts = await db.NotificationDeliveries.AsNoTracking()
            .Where(d => d.CreatedAt >= start && d.CreatedAt < end)
            .GroupBy(d => new { d.Channel, d.Status })
            .Select(g => new { g.Key.Channel, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);

        var channels = NotificationChannelRegistry.ExternalChannels.Select(channel => new DeliveryChannelSummary(
            channel.ToString(),
            registry.ProviderOf(channel),
            Enum.GetValues<DeliveryStatus>().Select(status => new DeliveryStatusCount(
                status.ToString(),
                counts.FirstOrDefault(c => c.Channel == channel && c.Status == status)?.Count ?? 0)).ToList())).ToList();

        return Results.Ok(new DeliverySummaryResponse(start, end, channels));
    }

    private static TemplateResponse ToResponse(NotificationTemplate t)
        => new(t.Id, t.NotificationType, t.Channel.ToString(), t.Locale, t.Version, t.Subject, t.Body, t.IsActive, t.CreatedAt);

    private static IResult Unauthorized(HttpContext httpContext)
        => Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

    public sealed record RegisterPushTokenRequest(PushPlatform Platform, string Token, string? AppVersion = null);

    public sealed record PushTokenResponse(Guid Id, string Platform, string? AppVersion, DateTimeOffset LastSeenAtUtc);

    public sealed record PushTokenRemovedResponse(Guid Id, bool Removed);

    public sealed record PreferenceItem(string Category, NotificationChannel Channel, bool Enabled);

    public sealed record UpdatePreferencesRequest(string? PreferredLocale = null, List<PreferenceItem>? Preferences = null);

    public sealed record PreferenceChannel(string Channel, bool Enabled, bool ProviderAvailable);

    public sealed record PreferenceCategory(string Category, bool Mandatory, IReadOnlyList<PreferenceChannel> Channels);

    public sealed record PreferencesResponse(string PreferredLocale, IReadOnlyList<PreferenceCategory> Categories);

    public sealed record CreateTemplateRequest(string NotificationType, NotificationChannel Channel, string Locale, string? Subject, string Body);

    public sealed record UpdateTemplateRequest(string? Subject, string Body);

    public sealed record TemplateResponse(
        Guid Id,
        string NotificationType,
        string Channel,
        string Locale,
        int Version,
        string? Subject,
        string Body,
        bool IsActive,
        DateTimeOffset CreatedAtUtc);

    public sealed record DeliveryStatusCount(string Status, int Count);

    public sealed record DeliveryChannelSummary(string Channel, string Provider, IReadOnlyList<DeliveryStatusCount> Statuses);

    public sealed record DeliverySummaryResponse(DateTimeOffset FromUtc, DateTimeOffset ToUtc, IReadOnlyList<DeliveryChannelSummary> Channels);
}
