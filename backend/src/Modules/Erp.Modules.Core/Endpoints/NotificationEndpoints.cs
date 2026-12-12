using Erp.Modules.Core.Data;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/notifications")
            .RequireAuthorization();

        group.MapGet("/", GetMyNotifications)
            .WithName("GetMyNotifications")
            .Produces<PagedResult<NotificationResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        group.MapGet("/unread-count", GetUnreadCount)
            .WithName("GetMyUnreadNotificationsCount")
            .Produces<UnreadCountResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        group.MapPatch("/{id:guid}/read", MarkAsRead)
            .WithName("MarkNotificationAsRead")
            .WithErrorCodes("NOTIFICATION_NOT_FOUND")
            .Produces<NotificationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPatch("/read-all", MarkAllAsRead)
            .WithName("MarkAllNotificationsAsRead")
            .Produces<MarkAllReadResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        group.MapDelete("/{id:guid}", DeleteNotification)
            .WithName("DeleteNotification")
            .WithErrorCodes("NOTIFICATION_NOT_FOUND")
            .Produces<DeleteNotificationResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetMyNotifications(
        [AsParameters] PagedRequest pagedRequest,
        bool? unreadOnly,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var userId = currentUser.UserId.Value;

        var query = db.Notifications
            .AsNoTracking()
            .Where(n => !n.IsDeleted && n.RecipientUserId == userId);

        if (unreadOnly == true)
            query = query.Where(n => !n.IsRead);

        var result = await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .Select(n => new NotificationResponse(
                n.Id,
                n.RecipientUserId,
                n.Type,
                n.Title,
                n.Message,
                n.MetadataJson,
                n.IsRead,
                n.ReadAtUtc,
                n.CreatedAtUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetUnreadCount(
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var count = await db.Notifications
            .AsNoTracking()
            .CountAsync(n => !n.IsDeleted && n.RecipientUserId == currentUser.UserId.Value && !n.IsRead, ct);

        return Results.Ok(new UnreadCountResponse(count));
    }

    private static async Task<IResult> MarkAsRead(
        Guid id,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var userId = currentUser.UserId.Value;
        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && !n.IsDeleted && n.RecipientUserId == userId, ct);

        if (notification is null)
            return Results.NotFound(ErrorResponse.NotFound("Notification could not be found.", code: "NOTIFICATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        notification.MarkAsRead();
        await db.SaveChangesAsync(ct);

        return Results.Ok(new NotificationResponse(
            notification.Id,
            notification.RecipientUserId,
            notification.Type,
            notification.Title,
            notification.Message,
            notification.MetadataJson,
            notification.IsRead,
            notification.ReadAtUtc,
            notification.CreatedAtUtc));
    }

    private static async Task<IResult> MarkAllAsRead(
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var now = DateTimeOffset.UtcNow;
        var updatedCount = await db.Notifications
            .Where(n => !n.IsDeleted && n.RecipientUserId == currentUser.UserId.Value && !n.IsRead)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAtUtc, now)
                .SetProperty(n => n.UpdatedAt, now), ct);

        return Results.Ok(new MarkAllReadResponse(updatedCount));
    }

    private static async Task<IResult> DeleteNotification(
        Guid id,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

        var now = DateTimeOffset.UtcNow;
        var deleted = await db.Notifications
            .Where(n => n.Id == id && !n.IsDeleted && n.RecipientUserId == currentUser.UserId.Value)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(n => n.IsDeleted, true)
                .SetProperty(n => n.DeletedAt, now)
                .SetProperty(n => n.UpdatedAt, now), ct);

        if (deleted == 0)
            return Results.NotFound(ErrorResponse.NotFound("Notification could not be found.", code: "NOTIFICATION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        return Results.Ok(new DeleteNotificationResponse(id, true));
    }

    public sealed record NotificationResponse(
        Guid Id,
        Guid RecipientUserId,
        string Type,
        string Title,
        string Message,
        string? MetadataJson,
        bool IsRead,
        DateTimeOffset? ReadAtUtc,
        DateTimeOffset CreatedAtUtc);

    public sealed record UnreadCountResponse(int UnreadCount);

    public sealed record MarkAllReadResponse(int UpdatedCount);

    public sealed record DeleteNotificationResponse(Guid Id, bool Deleted);
}
