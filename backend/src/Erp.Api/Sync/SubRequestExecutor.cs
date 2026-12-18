using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Erp.Api.Middleware;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Messaging;

namespace Erp.Api.Sync;

// Holds the application pipeline from the exception handler onwards (routing, authentication, authorization,
// idempotency, endpoints); captured once in Program.cs when the pipeline is built.
public sealed class SubRequestPipeline
{
    public RequestDelegate? Next { get; set; }
}

internal sealed class RequestBodyDetection(bool canHaveBody) : IHttpRequestBodyDetectionFeature
{
    public bool CanHaveBody { get; } = canHaveBody;
}

public sealed class SubRequestExecutor
{
    private readonly SubRequestPipeline _pipeline;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<SubRequestExecutor> _logger;

    public SubRequestExecutor(
        SubRequestPipeline pipeline,
        IServiceScopeFactory scopeFactory,
        IHttpContextAccessor httpContextAccessor,
        ILogger<SubRequestExecutor> logger)
    {
        _pipeline = pipeline;
        _scopeFactory = scopeFactory;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public Task<SyncBatchOperationResult> ExecuteAsync(HttpContext outer, SyncBatchOperation operation, CancellationToken ct)
    {
        // Each operation runs in its own execution context, so setting its HttpContext in IHttpContextAccessor and its
        // integration-event scope never clears or mixes with the outer batch request's values.
        Task<SyncBatchOperationResult> task;
        using (ExecutionContext.SuppressFlow())
            task = Task.Run(() => RunAsync(outer, operation, ct), CancellationToken.None);
        return task;
    }

    private async Task<SyncBatchOperationResult> RunAsync(HttpContext outer, SyncBatchOperation operation, CancellationToken ct)
    {
        var pipeline = _pipeline.Next ?? throw new InvalidOperationException("The sub-request pipeline was not captured.");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.TraceIdentifier = $"{outer.TraceIdentifier}:{operation.OperationId:N}";
        context.RequestAborted = ct;
        context.Connection.RemoteIpAddress = outer.Connection.RemoteIpAddress;
        context.Items[IdempotencyMiddleware.BatchOperationItemKey] = true;

        var request = context.Request;
        request.Method = operation.Method.ToUpperInvariant();
        request.Scheme = outer.Request.Scheme;
        request.Host = outer.Request.Host;
        request.PathBase = outer.Request.PathBase;
        var target = ApiVersioning.Normalize(operation.Path);
        var queryStart = target.IndexOf('?');
        request.Path = new PathString(queryStart < 0 ? target : target[..queryStart]);
        request.QueryString = queryStart < 0 ? QueryString.Empty : new QueryString(target[queryStart..]);
        request.Headers.Authorization = outer.Request.Headers.Authorization;
        request.Headers.AcceptLanguage = outer.Request.Headers.AcceptLanguage;
        request.Headers[IdempotencyHeaders.Key] = operation.IdempotencyKey;

        if (operation.Body is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } body)
        {
            var bytes = Encoding.UTF8.GetBytes(body.GetRawText());
            request.ContentType = "application/json";
            request.ContentLength = bytes.Length;
            request.Body = new MemoryStream(bytes);
        }

        // Minimal API body binding reads a body only when the server reports that the request can have one.
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new RequestBodyDetection(request.ContentLength > 0));

        var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        _httpContextAccessor.HttpContext = context;
        try
        {
            using (IntegrationEventCollector.BeginScope())
            {
                await pipeline(context);
                await scope.ServiceProvider.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(CancellationToken.None);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Sync batch operation {OperationId} failed outside the exception handler.", operation.OperationId);
            return new SyncBatchOperationResult(operation.OperationId, SyncBatchOperationStatus.Failed, StatusCodes.Status500InternalServerError,
                "INTERNAL_ERROR", "Something went wrong on our end. Please try again later.", null);
        }
        finally
        {
            _httpContextAccessor.HttpContext = null;
        }

        return Classify(operation.OperationId, context.Response, responseBody);
    }

    private static SyncBatchOperationResult Classify(Guid operationId, HttpResponse response, MemoryStream body)
    {
        var statusCode = response.StatusCode;
        JsonElement? json = null;
        if (body.Length > 0 && response.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
        {
            try
            {
                using var document = JsonDocument.Parse(body.ToArray());
                json = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                json = null;
            }
        }

        if (statusCode is >= 200 and < 300)
        {
            var status = response.Headers.ContainsKey(IdempotencyHeaders.Replayed)
                ? SyncBatchOperationStatus.Duplicate
                : SyncBatchOperationStatus.Applied;
            return new SyncBatchOperationResult(operationId, status, statusCode, null, null, json);
        }

        string? code = null;
        string? message = null;
        if (json is { ValueKind: JsonValueKind.Object } error)
        {
            if (error.TryGetProperty("code", out var codeValue) && codeValue.ValueKind == JsonValueKind.String)
                code = codeValue.GetString();
            if (error.TryGetProperty("message", out var messageValue) && messageValue.ValueKind == JsonValueKind.String)
                message = messageValue.GetString();
        }

        var outcome = statusCode switch
        {
            StatusCodes.Status409Conflict => SyncBatchOperationStatus.Conflict,
            StatusCodes.Status408RequestTimeout or StatusCodes.Status429TooManyRequests or >= 500 => SyncBatchOperationStatus.Failed,
            _ => SyncBatchOperationStatus.Rejected
        };

        code ??= statusCode >= 500 ? "INTERNAL_ERROR" : "BAD_REQUEST";
        return new SyncBatchOperationResult(operationId, outcome, statusCode, code, message, null);
    }
}
