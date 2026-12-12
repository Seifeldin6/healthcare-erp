using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Erp.Modules.Core.Endpoints;

// Platform owner view of cross-module delivery. Each module's outbox is read through its IOutboxStore, never by
// querying another module's DbContext. Payloads are not returned (they can contain patient identifiers).
public static class AdminOutboxEndpoints
{
    private const int MaxTake = 200;

    public static IEndpointRouteBuilder MapAdminOutboxEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/outbox")
            .RequireAuthorization(Policies.SuperAdmin);

        group.MapGet("/", GetOutbox)
            .WithName("AdminGetOutbox")
            .Produces<OutboxOverviewResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        group.MapPost("/{module}/{messageId:guid}/requeue", RequeueMessage)
            .WithName("AdminRequeueOutboxMessage")
            .WithErrorCodes("OUTBOX_MESSAGE_NOT_FOUND")
            .Produces<RequeueOutboxMessageResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetOutbox(
        OutboxMessageStatus? status,
        int? take,
        [FromServices] IEnumerable<IOutboxStore> stores,
        CancellationToken ct)
    {
        var listed = status ?? OutboxMessageStatus.DeadLettered;
        var limit = Math.Clamp(take ?? 50, 1, MaxTake);

        var modules = new List<OutboxModuleCounts>();
        var messages = new List<OutboxMessageSummary>();
        foreach (var store in stores)
        {
            modules.Add(new OutboxModuleCounts(
                store.Module,
                await store.CountAsync(OutboxMessageStatus.Pending, ct),
                await store.CountAsync(OutboxMessageStatus.Processing, ct),
                await store.CountAsync(OutboxMessageStatus.DeadLettered, ct)));
            messages.AddRange(await store.ListAsync(listed, limit, ct));
        }

        return Results.Ok(new OutboxOverviewResponse(
            modules,
            messages.OrderByDescending(m => m.OccurredAtUtc).Take(limit).ToList()));
    }

    private static async Task<IResult> RequeueMessage(
        string module,
        Guid messageId,
        RequeueOutboxMessageRequest request,
        [FromServices] IEnumerable<IOutboxStore> stores,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IIntegrationEventDispatcher dispatcher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var store = stores.FirstOrDefault(s => string.Equals(s.Module, module, StringComparison.OrdinalIgnoreCase));
        if (store is null || !await store.RequeueAsync(messageId, ct))
            return Results.NotFound(ErrorResponse.NotFound("No dead-lettered message with this id exists in that module.", code: "OUTBOX_MESSAGE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            null,
            ModuleNames.Core,
            nameof(OutboxMessage),
            messageId.ToString(),
            AuditActionType.RequeueOutboxMessage,
            null,
            JsonSerializer.Serialize(new { Module = store.Module }),
            request.Reason.Trim()));
        await db.SaveChangesAsync(ct);

        await dispatcher.DispatchDueAsync(ct);
        return Results.Ok(new RequeueOutboxMessageResponse(store.Module, messageId));
    }

    public sealed record OutboxModuleCounts(string Module, int Pending, int Processing, int DeadLettered);

    public sealed record OutboxOverviewResponse(IReadOnlyList<OutboxModuleCounts> Modules, IReadOnlyList<OutboxMessageSummary> Messages);

    public sealed record RequeueOutboxMessageRequest(string Reason = "");

    public sealed record RequeueOutboxMessageResponse(string Module, Guid MessageId);
}
