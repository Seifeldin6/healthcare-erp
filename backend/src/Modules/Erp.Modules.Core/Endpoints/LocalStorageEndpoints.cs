using Erp.Modules.Core.Media.Storage;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace Erp.Modules.Core.Endpoints;

// Development and test stand-in for the storage server: the signed links of LocalFileStorageService land here. With
// S3 storage (every other environment) these routes answer 404 and clients talk to the storage server directly.
public static class LocalStorageEndpoints
{
    public static IEndpointRouteBuilder MapLocalStorageEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/files/local");

        // The signed token is the authorization, exactly like an S3 pre-signed URL.
        group.MapPut("/{token}", Upload)
            .AllowAnonymous()
            .WithoutIdempotency()
            .ExcludeFromDescription()
            .WithName("LocalStorageUpload")
            .WithErrorCodes("STORAGE_LINK_INVALID", "FILE_TOO_LARGE");

        group.MapGet("/{token}", Download)
            .AllowAnonymous()
            .ExcludeFromDescription()
            .WithName("LocalStorageDownload")
            .WithErrorCodes("STORAGE_LINK_INVALID");

        return app;
    }

    private static async Task<IResult> Upload(string token, HttpContext httpContext, CancellationToken ct)
    {
        if (!TryGetLocalStorage(httpContext, out var storage, out var signer))
            return NotFound(httpContext);

        var grant = signer.Validate(token, "PUT", DateTimeOffset.UtcNow);
        var contentType = httpContext.Request.ContentType?.Split(';', 2)[0].Trim();
        if (grant is null || !string.Equals(contentType, grant.ContentType, StringComparison.OrdinalIgnoreCase))
            return InvalidLink(httpContext);

        if (httpContext.Request.ContentLength > grant.MaxSizeBytes)
            return TooLarge(httpContext);

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await httpContext.Request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > grant.MaxSizeBytes)
                return TooLarge(httpContext);
            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        await storage.WriteAsync(grant.Key, buffer, grant.ContentType, ct);
        return Results.Ok();
    }

    private static async Task<IResult> Download(string token, HttpContext httpContext, CancellationToken ct)
    {
        if (!TryGetLocalStorage(httpContext, out var storage, out var signer))
            return NotFound(httpContext);

        var grant = signer.Validate(token, "GET", DateTimeOffset.UtcNow);
        if (grant is null)
            return InvalidLink(httpContext);

        var stream = await storage.OpenReadAsync(grant.Key, ct);
        if (stream is null)
            return NotFound(httpContext);

        httpContext.Response.Headers[HeaderNames.ContentDisposition] = ContentDispositionHeader.Build(grant.FileName ?? "file", grant.Inline);
        httpContext.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        return Results.File(stream, grant.ContentType, enableRangeProcessing: true);
    }

    private static bool TryGetLocalStorage(HttpContext httpContext, out LocalFileStorageService storage, out LocalStorageLinkSigner signer)
    {
        storage = (httpContext.RequestServices.GetRequiredService<IFileStorageService>() as LocalFileStorageService)!;
        signer = httpContext.RequestServices.GetRequiredService<LocalStorageLinkSigner>();
        return storage is not null;
    }

    private static IResult NotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The requested resource was not found.", code: "RESOURCE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult InvalidLink(HttpContext httpContext)
        => Results.Json(ErrorResponse.Forbidden("The signed storage link is invalid or expired.", code: "STORAGE_LINK_INVALID", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

    private static IResult TooLarge(HttpContext httpContext)
        => Results.BadRequest(ErrorResponse.BadRequest("The file is larger than the signed link allows.", code: "FILE_TOO_LARGE", traceId: httpContext.TraceIdentifier));
}
