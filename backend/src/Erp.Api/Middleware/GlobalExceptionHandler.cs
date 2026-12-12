using System.Text.Json;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Api.Middleware;

// Maps unhandled exceptions to ErrorResponse. Only domain exceptions carry a client-facing message; everything else
// gets a fixed message, so raw exception, database or gateway text never reaches a client.
internal sealed class GlobalExceptionHandler : IExceptionHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (httpContext.Request.Path.StartsWithSegments("/hubs"))
            return false;

        var traceId = httpContext.TraceIdentifier;

        var (statusCode, error) = exception switch
        {
            DomainException ex => (
                ex.StatusCode,
                new ErrorResponse(false, ex.StatusCode, ex.Code, ex.Message, null, traceId)),
            BadHttpRequestException => (
                StatusCodes.Status400BadRequest,
                ErrorResponse.BadRequest("The submitted data format is invalid.", code: "INVALID_DATA_FORMAT", traceId: traceId)),
            DbUpdateConcurrencyException => (
                StatusCodes.Status409Conflict,
                ErrorResponse.Conflict("The resource was changed by another request. Reload it and try again.", code: "CONCURRENCY_CONFLICT", traceId: traceId)),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => (
                StatusCodes.Status409Conflict,
                ErrorResponse.Conflict("A resource with the same unique value already exists.", code: "DUPLICATE_RESOURCE", traceId: traceId)),
            _ => (
                StatusCodes.Status500InternalServerError,
                ErrorResponse.InternalError("Something went wrong on our end. Please try again later.", code: "INTERNAL_ERROR", traceId: traceId))
        };

        if (statusCode >= StatusCodes.Status500InternalServerError)
            _logger.LogError(exception, "Unhandled exception for {Method} {Path} (trace {TraceId}).", httpContext.Request.Method, httpContext.Request.Path, traceId);

        httpContext.Response.StatusCode = statusCode;
        httpContext.Response.ContentType = "application/json";

        await httpContext.Response.WriteAsJsonAsync(error, JsonOptions, cancellationToken);
        return true;
    }
}
