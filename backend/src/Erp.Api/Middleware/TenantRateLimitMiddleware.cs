using System.Globalization;
using System.Threading.RateLimiting;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Observability;
using Erp.SharedKernel.Responses;

namespace Erp.Api.Middleware;

// One shared budget of API requests per tenant, so one busy tenant cannot slow the others. The limit per minute comes
// from the tenant's plan (or RateLimiting:TenantRequestsPerMinute); a sliding one-minute window in six segments. Limits
// are kept per API instance. Callers without a tenant (patients, independent consultants, SuperAdmin, anonymous) are
// not counted here; they have their own per-route limits.
public sealed class TenantRateLimitMiddleware
{
    public const string ErrorCode = "TENANT_RATE_LIMITED";
    public const string Policy = "tenant";

    private readonly RequestDelegate _next;

    public TenantRateLimitMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ICurrentUserService currentUser, ITenantPlanLimitsReader planLimits, TenantRequestLimiter limiter)
    {
        if (context.Request.Path.StartsWithSegments("/health") ||
            !currentUser.IsAuthenticated ||
            currentUser.Role == Roles.SuperAdmin ||
            currentUser.TenantId is not { } tenantId)
        {
            await _next(context);
            return;
        }

        var limit = await planLimits.GetApiRequestsPerMinuteAsync(tenantId, context.RequestAborted);
        using var lease = limiter.Acquire(tenantId, limit);
        if (lease.IsAcquired)
        {
            await _next(context);
            return;
        }

        ErpTelemetry.RecordRateLimitRejection(Policy);
        var retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) && wait > TimeSpan.Zero
            ? wait
            : TenantRequestLimiter.SegmentLength;
        context.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        await Results.Json(
                ErrorResponse.TooManyRequests(
                    "Your organization reached its request limit for the last minute. Please wait and try again.",
                    code: ErrorCode,
                    traceId: context.TraceIdentifier),
                statusCode: StatusCodes.Status429TooManyRequests)
            .ExecuteAsync(context);
    }
}

// Singleton per API instance. Keyed by tenant and limit, so a plan change starts a fresh window at the new limit and the
// old partition goes idle.
public sealed class TenantRequestLimiter : IDisposable
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private const int Segments = 6;

    public static TimeSpan SegmentLength => Window / Segments;

    private readonly PartitionedRateLimiter<(Guid TenantId, int Limit)> _limiter =
        PartitionedRateLimiter.Create<(Guid TenantId, int Limit), (Guid TenantId, int Limit)>(
            key => RateLimitPartition.GetSlidingWindowLimiter(key, k => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = k.Limit,
                Window = Window,
                SegmentsPerWindow = Segments,
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    public RateLimitLease Acquire(Guid tenantId, int limit) => _limiter.AttemptAcquire((tenantId, Math.Max(1, limit)));

    public void Dispose() => _limiter.Dispose();
}
