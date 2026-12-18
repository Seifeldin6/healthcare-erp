using System.Text.Json;
using System.Text.RegularExpressions;
using Erp.SharedKernel.Responses;

namespace Erp.Api.Middleware;

// URL-segment versioning: /api/v1/... is the canonical form and the unversioned /api/... routes stay permanent aliases of
// v1. The prefix is removed before routing, so every endpoint, policy, idempotency key and sync batch operation behaves
// identically under both forms and a future /api/v2 can be mapped next to the existing routes.
public static partial class ApiVersioning
{
    public const string CurrentVersion = "v1";
    public const string HeaderName = "Api-Version";
    public const string CanonicalPrefix = "/api/v1";

    [GeneratedRegex(@"^/api/v(?<n>\d+)(?=/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VersionPrefix();

    // Returns false only for a version this server does not serve (for example /api/v2); unversioned paths pass through.
    public static bool TryNormalize(PathString path, out PathString normalized, out bool unsupportedVersion)
    {
        normalized = path;
        unsupportedVersion = false;

        var match = VersionPrefix().Match(path.Value ?? string.Empty);
        if (!match.Success)
            return true;

        if (match.Groups["n"].Value != "1")
        {
            unsupportedVersion = true;
            return false;
        }

        normalized = new PathString("/api" + path.Value![match.Length..]);
        return true;
    }

    public static string Normalize(string pathAndQuery)
    {
        var queryStart = pathAndQuery.IndexOf('?');
        var path = queryStart < 0 ? pathAndQuery : pathAndQuery[..queryStart];
        var query = queryStart < 0 ? string.Empty : pathAndQuery[queryStart..];
        return TryNormalize(new PathString(path), out var normalized, out _) ? normalized.Value + query : pathAndQuery;
    }

    public static IApplicationBuilder UseApiVersioning(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                await next(context);
                return;
            }

            if (!TryNormalize(context.Request.Path, out var normalized, out var unsupported))
            {
                if (unsupported)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsJsonAsync(
                        ErrorResponse.NotFound("This API version is not supported. Use /api/v1.", code: "API_VERSION_UNSUPPORTED", traceId: context.TraceIdentifier),
                        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                    return;
                }
            }

            context.Request.Path = normalized;
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[HeaderName] = CurrentVersion;
                return Task.CompletedTask;
            });
            await next(context);
        });
    }
}
