using System.Buffers;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.Extensions.Options;

namespace Erp.Api.Middleware;

// Authenticated POST, PUT, PATCH and DELETE requests that carry an Idempotency-Key run once per user and key: the first
// response (2xx and final 4xx) is stored for Idempotency:RetentionHours and replayed with Idempotent-Replayed: true to
// every retry with the same request. 5xx, 401, 408, 429 and unhandled exceptions release the key so a retry runs again.
public sealed class IdempotencyMiddleware
{
    public const string BatchOperationItemKey = "erp.sync.batch_operation";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly RequestDelegate _next;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IdempotencyOptions _options;

    public IdempotencyMiddleware(RequestDelegate next, IServiceScopeFactory scopeFactory, IOptions<IdempotencyOptions> options)
    {
        _next = next;
        _scopeFactory = scopeFactory;
        _options = options.Value;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var skip = context.GetEndpoint()?.Metadata.GetMetadata<SkipIdempotencyMetadata>() is not null;

        // A queued offline operation must be safe to retry, so endpoints that cannot be idempotent are refused in a batch.
        if (skip && context.Items.ContainsKey(BatchOperationItemKey))
        {
            await WriteErrorAsync(context, ErrorResponse.BadRequest(
                "This endpoint cannot be used in a sync batch.", code: "BATCH_OPERATION_NOT_SUPPORTED", traceId: context.TraceIdentifier));
            return;
        }

        var method = context.Request.Method;
        if (skip ||
            !(HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method)) ||
            !context.Request.Headers.TryGetValue(IdempotencyHeaders.Key, out var keyValues))
        {
            await _next(context);
            return;
        }

        var key = keyValues.ToString();
        if (keyValues.Count != 1 || !IdempotencyHeaders.IsValidKey(key))
        {
            await WriteErrorAsync(context, ErrorResponse.BadRequest(
                $"The {IdempotencyHeaders.Key} header must be {IdempotencyHeaders.MinKeyLength} to {IdempotencyHeaders.MaxKeyLength} characters of letters, digits, '.', '_', ':' or '-'.",
                code: "IDEMPOTENCY_KEY_INVALID",
                traceId: context.TraceIdentifier));
            return;
        }

        // Keys are scoped per user; an anonymous request has no scope to store the result under.
        if (ResolveUserId(context.User) is not { } userId)
        {
            await _next(context);
            return;
        }

        var path = context.Request.Path.Value ?? string.Empty;
        var fingerprint = await ComputeFingerprintAsync(context.Request, path);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        var claim = await store.ClaimAsync(userId, key, fingerprint, method, Truncate(path, 2048), context.RequestAborted);

        switch (claim.Outcome)
        {
            case IdempotencyClaimOutcome.KeyReused:
                await WriteErrorAsync(context, new ErrorResponse(
                    false,
                    StatusCodes.Status422UnprocessableEntity,
                    "IDEMPOTENCY_KEY_REUSED",
                    "This idempotency key was already used for a different request.",
                    null,
                    context.TraceIdentifier));
                return;
            case IdempotencyClaimOutcome.InProgress:
                await WriteErrorAsync(context, ErrorResponse.Conflict(
                    "A request with this idempotency key is still being processed. Retry later.",
                    code: "IDEMPOTENCY_KEY_IN_PROGRESS",
                    traceId: context.TraceIdentifier));
                return;
            case IdempotencyClaimOutcome.Replay:
                await ReplayAsync(context, claim.Response!);
                return;
        }

        await ExecuteAndStoreAsync(context, store, claim.RecordId);
    }

    private async Task ExecuteAndStoreAsync(HttpContext context, IIdempotencyStore store, Guid recordId)
    {
        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await _next(context);
        }
        catch
        {
            context.Response.Body = originalBody;
            await store.ReleaseAsync(recordId, CancellationToken.None);
            throw;
        }

        context.Response.Body = originalBody;

        // The work has committed by now; recording its result must not depend on the client still being connected.
        var statusCode = context.Response.StatusCode;
        if (IsFinalResult(statusCode))
        {
            var body = buffer.Length <= _options.MaxStoredResponseBytes ? buffer.ToArray() : null;
            await store.CompleteAsync(
                recordId,
                new StoredIdempotentResponse(statusCode, context.Response.ContentType, context.Response.Headers.Location.ToString() is { Length: > 0 } location ? location : null, body),
                CancellationToken.None);
        }
        else
        {
            await store.ReleaseAsync(recordId, CancellationToken.None);
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(originalBody, context.RequestAborted);
    }

    private static bool IsFinalResult(int statusCode)
        => statusCode < StatusCodes.Status500InternalServerError &&
           statusCode is not (StatusCodes.Status401Unauthorized or StatusCodes.Status408RequestTimeout or StatusCodes.Status429TooManyRequests);

    private static async Task ReplayAsync(HttpContext context, StoredIdempotentResponse stored)
    {
        context.Response.StatusCode = stored.StatusCode;
        context.Response.Headers[IdempotencyHeaders.Replayed] = "true";
        if (stored.ContentType is not null)
            context.Response.ContentType = stored.ContentType;
        if (stored.Location is not null)
            context.Response.Headers.Location = stored.Location;
        if (stored.Body is { Length: > 0 } body)
            await context.Response.Body.WriteAsync(body, context.RequestAborted);
    }

    private static async Task<string> ComputeFingerprintAsync(HttpRequest request, string path)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"{request.Method.ToUpperInvariant()}\n{path.ToLowerInvariant()}{request.QueryString.Value}\n"));

        request.EnableBuffering();
        var chunk = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = await request.Body.ReadAsync(chunk.AsMemory(0, chunk.Length), request.HttpContext.RequestAborted)) > 0)
                hash.AppendData(chunk, 0, read);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
            request.Body.Position = 0;
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static Guid? ResolveUserId(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
            return null;
        var value = user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }

    private static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];

    private static Task WriteErrorAsync(HttpContext context, ErrorResponse error)
    {
        context.Response.StatusCode = error.StatusCode;
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsJsonAsync(error, JsonOptions);
    }
}
