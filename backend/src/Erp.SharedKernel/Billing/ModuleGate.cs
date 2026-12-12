using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.SharedKernel.Billing;

public enum ModuleAccess
{
    // The tenant never subscribed to the module.
    NotEnabled,
    // Pending, expired after the grace period, suspended or removed: reads only, data is kept.
    ReadOnly,
    // Paid, or inside the grace period after the paid period.
    Enabled
}

// Implemented by Core from the tenant's subscription (cached briefly, evicted on every subscription change).
public interface ITenantModuleAccess
{
    Task<ModuleAccess> GetAccessAsync(Guid tenantId, string module, CancellationToken ct);

    // Tenants whose access to the module is Enabled, for public listings (patients never see the others).
    Task<IReadOnlyCollection<Guid>> GetEnabledTenantIdsAsync(string module, CancellationToken ct);
}

// The module an endpoint belongs to; ModuleGateMiddleware checks it against the caller's tenant.
public sealed record RequiredModuleMetadata(string Module);

// Marks a write that finishes work already started (check-in, visit, cancellation, refund, chat of a paid consultation),
// which stays allowed while the module is read-only. Patients and money must never be stuck by a lapsed subscription.
// The most specific marker wins, so a group can allow its writes and one endpoint (new activity) can block again.
public sealed record ModuleReadOnlyWritesMetadata(bool Allowed)
{
    public static readonly ModuleReadOnlyWritesMetadata Allow = new(true);
    public static readonly ModuleReadOnlyWritesMetadata Block = new(false);
}

public static class ModuleGate
{
    public const string ModuleNotEnabledCode = "MODULE_NOT_ENABLED";
    public const string SubscriptionInactiveCode = "SUBSCRIPTION_INACTIVE";

    public static TBuilder RequireModule<TBuilder>(this TBuilder builder, string module)
        where TBuilder : IEndpointConventionBuilder
        => builder
            .WithErrorCodes(ModuleNotEnabledCode, SubscriptionInactiveCode)
            .WithMetadata(new RequiredModuleMetadata(module));

    public static TBuilder AllowWhenModuleReadOnly<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(ModuleReadOnlyWritesMetadata.Allow);

    public static TBuilder BlockWhenModuleReadOnly<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(ModuleReadOnlyWritesMetadata.Block);

    // Runs after authentication and authorization and before idempotency, request binding and validation, so a module
    // the tenant lacks always answers 403 and the answer is never stored as an idempotent response.
    public static IApplicationBuilder UseModuleGate(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            var endpoint = context.GetEndpoint();
            var required = endpoint?.Metadata.GetMetadata<RequiredModuleMetadata>();
            if (required is null)
            {
                await next(context);
                return;
            }

            // SuperAdmin, patients and independent consultants have no tenant to gate; patient actions are gated by the
            // target's tenant inside the handlers.
            var currentUser = context.RequestServices.GetRequiredService<ICurrentUserService>();
            if (!currentUser.IsAuthenticated || currentUser.Role == Roles.SuperAdmin || currentUser.TenantId is not { } tenantId)
            {
                await next(context);
                return;
            }

            var access = await context.RequestServices.GetRequiredService<ITenantModuleAccess>()
                .GetAccessAsync(tenantId, required.Module, context.RequestAborted);
            var allowed = access == ModuleAccess.Enabled ||
                          (access == ModuleAccess.ReadOnly &&
                           (IsRead(context.Request.Method) || endpoint!.Metadata.GetMetadata<ModuleReadOnlyWritesMetadata>()?.Allowed == true));
            if (allowed)
            {
                await next(context);
                return;
            }

            await Denied(access, context).ExecuteAsync(context);
        });

    // The answer for a caller whose access is not Enabled (used by the middleware and by handlers that gate by the target).
    public static IResult Denied(ModuleAccess access, HttpContext httpContext)
        => access == ModuleAccess.NotEnabled
            ? Results.Json(
                ErrorResponse.Forbidden("This module is not part of the organization's subscription.", code: ModuleNotEnabledCode, traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden)
            : Results.Json(
                ErrorResponse.Forbidden("The organization's subscription for this module is inactive or expired. New activity is blocked.", code: SubscriptionInactiveCode, traceId: httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden);

    private static bool IsRead(string method)
        => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
}
