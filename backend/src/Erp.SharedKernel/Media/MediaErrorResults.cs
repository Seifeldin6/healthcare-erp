using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Http;

namespace Erp.SharedKernel.Media;

public static class MediaErrorResults
{
    // The media service returns business outcomes as typed errors; endpoints of every module answer them the same way.
    public static IResult ToResult(this MediaError error, HttpContext httpContext)
    {
        if (error.RetryAfterSeconds is { } retryAfter)
            httpContext.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return Results.Json(
            new ErrorResponse(false, error.StatusCode, error.Code, error.Message, null, httpContext.TraceIdentifier),
            statusCode: error.StatusCode);
    }
}
