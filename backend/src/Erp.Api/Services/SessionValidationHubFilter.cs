using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Erp.Modules.Core.Services;
using Microsoft.AspNetCore.SignalR;

namespace Erp.Api.Services;

// JWT validation only runs when a hub connection is opened. This filter re-checks the session on every hub invocation
// and registers each connection, so revoking a user or tenant also closes connections that only receive server pushes.
// Token expiry closes connections through CloseOnAuthenticationExpiration on the hub mappings.
public sealed class SessionValidationHubFilter : IHubFilter
{
    private readonly SessionValidator _sessionValidator;
    private readonly HubConnectionRegistry _connections;

    public SessionValidationHubFilter(SessionValidator sessionValidator, HubConnectionRegistry connections)
    {
        _sessionValidator = sessionValidator;
        _connections = connections;
    }

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        if (!await IsValidAsync(invocationContext.Context))
        {
            invocationContext.Context.Abort();
            throw new HubException("Your session is no longer valid. Please sign in again.");
        }

        return await next(invocationContext);
    }

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        var caller = context.Context;
        if (!await IsValidAsync(caller) || !TryGetUserId(caller.User, out var userId))
        {
            caller.Abort();
            return;
        }

        _connections.Register(new HubConnectionEntry(caller.ConnectionId, userId, caller.User?.FindFirstValue(AuthClaims.SecurityStamp), caller.Abort, SessionIdOf(caller.User)));
        await next(context);
    }

    public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        _connections.Unregister(context.Context.ConnectionId);
        await next(context, exception);
    }

    private async Task<bool> IsValidAsync(HubCallerContext caller)
        => TryGetUserId(caller.User, out var userId) &&
           await _sessionValidator.ValidateAsync(userId, caller.User?.FindFirstValue(AuthClaims.SecurityStamp), caller.ConnectionAborted, SessionIdOf(caller.User)) == SessionState.Valid;

    private static Guid? SessionIdOf(ClaimsPrincipal? user)
        => Guid.TryParse(user?.FindFirstValue(AuthClaims.SessionId) ?? user?.FindFirstValue(ClaimTypes.Sid), out var id) ? id : null;

    private static bool TryGetUserId(ClaimsPrincipal? user, out Guid userId)
        => Guid.TryParse(user?.FindFirstValue(ClaimTypes.NameIdentifier) ?? user?.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId);
}
