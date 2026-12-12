using System.Text.Json;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Responses;
using FluentValidation;

namespace Erp.Api.Sync;

public enum SyncBatchOperationStatus
{
    Applied,
    Duplicate,
    Conflict,
    Rejected,
    Failed
}

// One queued client change: the HTTP call the client would have made online. Body is the JSON request body (or null).
public sealed record SyncBatchOperation(
    Guid OperationId,
    string IdempotencyKey,
    string Method,
    string Path,
    JsonElement? Body = null);

public sealed record SyncBatchRequest(IReadOnlyList<SyncBatchOperation> Operations);

// Response is the endpoint's JSON body for Applied and Duplicate; Code and Message come from its ErrorResponse otherwise.
public sealed record SyncBatchOperationResult(
    Guid OperationId,
    SyncBatchOperationStatus Status,
    int StatusCode,
    string? Code,
    string? Message,
    JsonElement? Response);

public sealed record SyncBatchResponse(IReadOnlyList<SyncBatchOperationResult> Results);

public static class SyncBatchEndpoints
{
    public const int MaxOperations = 100;

    public static IEndpointRouteBuilder MapSyncBatchEndpoints(this IEndpointRouteBuilder app)
    {
        // Every operation runs through the full pipeline as its own request (authentication, the endpoint's policy,
        // validation, tenant guards, audit and idempotency), so the batch grants nothing the caller could not do online.
        app.MapPost("/api/sync/batch", ExecuteBatch)
            .RequireAuthorization()
            .WithoutIdempotency()
            .WithName("ExecuteSyncBatch")
            .WithErrorCodes("IDEMPOTENCY_KEY_INVALID")
            .WithSummary("Apply queued offline operations in order, each with its own idempotency key and result.")
            .Produces<SyncBatchResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<IResult> ExecuteBatch(
        SyncBatchRequest request,
        SubRequestExecutor executor,
        HttpContext httpContext)
    {
        var results = new List<SyncBatchOperationResult>(request.Operations.Count);
        foreach (var operation in request.Operations)
        {
            // A client that disconnected retries the whole batch with the same keys; finished operations replay.
            if (httpContext.RequestAborted.IsCancellationRequested)
                break;
            results.Add(await executor.ExecuteAsync(httpContext, operation, httpContext.RequestAborted));
        }

        return Results.Ok(new SyncBatchResponse(results));
    }
}

public sealed class SyncBatchRequestValidator : AbstractValidator<SyncBatchRequest>
{
    private static readonly string[] AllowedMethods = [HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete];

    public SyncBatchRequestValidator()
    {
        RuleFor(r => r.Operations)
            .NotNull()
            .Must(ops => ops.Count is >= 1 and <= SyncBatchEndpoints.MaxOperations)
            .WithMessage($"A batch must contain between 1 and {SyncBatchEndpoints.MaxOperations} operations.")
            .Must(ops => ops.Where(o => o is not null).Select(o => o.OperationId).Distinct().Count() == ops.Count(o => o is not null))
            .WithMessage("Operation ids must be unique within a batch.")
            .Must(ops => ops.Where(o => o is not null).Select(o => o.IdempotencyKey).Distinct(StringComparer.Ordinal).Count() == ops.Count(o => o is not null))
            .WithMessage("Idempotency keys must be unique within a batch.");

        RuleForEach(r => r.Operations).NotNull().ChildRules(op =>
        {
            op.RuleFor(o => o.OperationId).NotEmpty().WithMessage("Each operation needs a client-generated operation id.");
            op.RuleFor(o => o.IdempotencyKey)
                .Must(IdempotencyHeaders.IsValidKey)
                .WithErrorCode("IDEMPOTENCY_KEY_INVALID")
                .WithMessage($"Each operation needs an idempotency key of {IdempotencyHeaders.MinKeyLength} to {IdempotencyHeaders.MaxKeyLength} letters, digits, '.', '_', ':' or '-'.");
            op.RuleFor(o => o.Method)
                .Must(m => AllowedMethods.Contains(m, StringComparer.OrdinalIgnoreCase))
                .WithMessage("Operation method must be POST, PUT, PATCH or DELETE.");
            op.RuleFor(o => o.Path)
                .NotEmpty()
                .MaximumLength(2048)
                .Must(IsAllowedPath)
                .WithMessage("Operation path must be a relative API path under /api/ and cannot target authentication or the batch endpoint.");
        });
    }

    private static bool IsAllowedPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith("/api/", StringComparison.Ordinal))
            return false;

        // The versioned form (/api/v1/...) is an alias, so the restrictions below apply to the normalized path.
        var pathOnly = Erp.Api.Middleware.ApiVersioning.Normalize(path).Split('?', 2)[0];
        if (pathOnly.Contains("//", StringComparison.Ordinal) ||
            pathOnly.Contains("..", StringComparison.Ordinal) ||
            pathOnly.Contains('\\') ||
            pathOnly.Contains('#') ||
            pathOnly.Contains('%'))
            return false;

        return !pathOnly.StartsWith("/api/sync/", StringComparison.OrdinalIgnoreCase) &&
               !pathOnly.StartsWith("/api/core/auth", StringComparison.OrdinalIgnoreCase);
    }
}
