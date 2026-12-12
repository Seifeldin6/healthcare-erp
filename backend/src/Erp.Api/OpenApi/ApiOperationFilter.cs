using System.Text;
using System.Text.Json.Nodes;
using Erp.Api.Middleware;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Erp.Api.OpenApi;

// Completes every operation in the OpenAPI document from the endpoint's own metadata: a summary, the authorization
// requirement (policy and roles), the idempotency header, and every error response with the codes it can carry.
public sealed class ApiOperationFilter : IOperationFilter
{
    private readonly IAuthorizationPolicyProvider _policies;

    public ApiOperationFilter(IAuthorizationPolicyProvider policies)
    {
        _policies = policies;
    }

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        var method = context.ApiDescription.HttpMethod ?? "GET";
        var isMutation = method is "POST" or "PUT" or "PATCH" or "DELETE";

        if (string.IsNullOrWhiteSpace(operation.Summary))
        {
            var name = metadata.OfType<IEndpointNameMetadata>().FirstOrDefault()?.EndpointName;
            operation.Summary = name is null ? $"{method} /{context.ApiDescription.RelativePath}" : Humanize(name);
        }

        var anonymous = metadata.OfType<IAllowAnonymous>().Any();
        var authorize = metadata.OfType<IAuthorizeData>().ToList();
        var inlinePolicies = metadata.OfType<AuthorizationPolicy>().ToList();
        var requiresAuth = !anonymous && (authorize.Count > 0 || inlinePolicies.Count > 0);

        var description = new StringBuilder(operation.Description);
        if (description.Length > 0)
            description.Append("\n\n");

        if (requiresAuth)
        {
            description.Append(DescribeAuthorization(authorize, inlinePolicies));
        }
        else
        {
            operation.Security = new List<OpenApiSecurityRequirement>();
            description.Append("**Authorization:** none (public endpoint).");
        }

        var skipIdempotency = metadata.OfType<SkipIdempotencyMetadata>().Any();
        if (isMutation && requiresAuth && !skipIdempotency)
        {
            operation.Parameters ??= new List<IOpenApiParameter>();
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = IdempotencyHeaders.Key,
                In = ParameterLocation.Header,
                Required = false,
                Description = "Client-generated key (8 to 128 characters). A retry with the same key and body returns the first response with the Idempotent-Replayed header instead of repeating the change. Required for operations queued offline.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Example = JsonValue.Create("3f2c1d4e-op-0001") }
            });
        }

        var hasBody = context.ApiDescription.ParameterDescriptions.Any(p => p.Source == BindingSource.Body || p.Source == BindingSource.Form);
        var hasInput = hasBody || context.ApiDescription.ParameterDescriptions.Any(p => p.Source == BindingSource.Path || p.Source == BindingSource.Query);
        var hasPathParameter = context.ApiDescription.ParameterDescriptions.Any(p => p.Source == BindingSource.Path);

        var codes = new Dictionary<int, List<string>>();
        void Add(int status, params string[] values)
        {
            if (!codes.TryGetValue(status, out var list))
                codes[status] = list = [];
            foreach (var value in values.Where(v => !list.Contains(v)))
                list.Add(value);
        }

        if (requiresAuth)
        {
            Add(401, "SESSION_EXPIRED", "SESSION_REVOKED", "TENANT_DEACTIVATED");
            Add(403, "FORBIDDEN");
            Add(429, TenantRateLimitMiddleware.ErrorCode);
        }

        if (hasInput)
            Add(400, "VALIDATION_ERROR", "INVALID_DATA_FORMAT");
        if (hasPathParameter)
            Add(404, "RESOURCE_NOT_FOUND");
        if (isMutation)
            Add(409, "CONCURRENCY_CONFLICT", "DUPLICATE_RESOURCE");
        if (isMutation && requiresAuth && !skipIdempotency)
        {
            Add(400, "IDEMPOTENCY_KEY_INVALID");
            Add(409, "IDEMPOTENCY_KEY_IN_PROGRESS");
            Add(422, "IDEMPOTENCY_KEY_REUSED");
        }

        if (metadata.OfType<EnableRateLimitingAttribute>().Any())
        {
            Add(429, "TOO_MANY_REQUESTS");
            if (context.ApiDescription.RelativePath?.EndsWith("auth/login", StringComparison.OrdinalIgnoreCase) == true)
                Add(429, "LOGIN_LOCKED");
        }

        foreach (var code in metadata.OfType<EndpointErrorCodesMetadata>().SelectMany(m => m.Codes))
        {
            foreach (var status in ErrorCatalog.Find(code)!.Statuses)
                Add(status, code);
        }

        Add(500, "INTERNAL_ERROR");

        // A response the endpoint declares itself (for example a 404 on a list) still gets the standard codes of its status.
        foreach (var declared in operation.Responses?.Keys.Where(k => int.TryParse(k, out var s) && s >= 400).Select(int.Parse) ?? [])
        {
            if (!codes.ContainsKey(declared))
                Add(declared, ErrorCatalog.ForStatus(declared).Take(1).Select(e => e.Code).DefaultIfEmpty("INTERNAL_ERROR").First());
        }

        var errorSchema = context.SchemaGenerator.GenerateSchema(typeof(ErrorResponse), context.SchemaRepository);
        operation.Responses ??= new OpenApiResponses();

        foreach (var (status, statusCodes) in codes.OrderBy(kv => kv.Key))
        {
            var text = new StringBuilder("Error response. Possible codes:");
            foreach (var code in statusCodes)
                text.Append($"\n- `{code}`: {ErrorCatalog.Find(code)?.Meaning}");

            var key = status.ToString();
            var first = ErrorCatalog.Find(statusCodes[0]);
            var example = new JsonObject
            {
                ["success"] = false,
                ["statusCode"] = status,
                ["code"] = statusCodes[0],
                ["message"] = first?.Meaning,
                ["errors"] = null,
                ["traceId"] = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
            };

            if (operation.Responses.TryGetValue(key, out var existing) && existing is OpenApiResponse response)
            {
                response.Description = text.ToString();
                response.Content ??= new Dictionary<string, OpenApiMediaType>();
                if (!response.Content.TryGetValue("application/json", out var media))
                    response.Content["application/json"] = media = new OpenApiMediaType { Schema = errorSchema };
                media.Example = example;
            }
            else
            {
                operation.Responses[key] = new OpenApiResponse
                {
                    Description = text.ToString(),
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["application/json"] = new OpenApiMediaType { Schema = errorSchema, Example = example }
                    }
                };
            }
        }

        operation.Description = description.ToString();
    }

    private string DescribeAuthorization(IReadOnlyList<IAuthorizeData> authorize, IReadOnlyList<AuthorizationPolicy> inlinePolicies)
    {
        var parts = new List<string>();
        foreach (var inline in inlinePolicies)
        {
            var roles = inline.Requirements.OfType<RolesAuthorizationRequirement>().SelectMany(r => r.AllowedRoles).Distinct().ToList();
            if (roles.Count > 0)
                parts.Add($"roles: {string.Join(", ", roles)}");
        }

        foreach (var data in authorize)
        {
            if (!string.IsNullOrWhiteSpace(data.Policy))
            {
                var policy = _policies.GetPolicyAsync(data.Policy).GetAwaiter().GetResult();
                var roles = policy?.Requirements.OfType<RolesAuthorizationRequirement>().SelectMany(r => r.AllowedRoles).Distinct().ToList() ?? [];
                parts.Add(roles.Count > 0
                    ? $"policy `{data.Policy}` (roles: {string.Join(", ", roles)})"
                    : $"policy `{data.Policy}`");
            }
            else if (!string.IsNullOrWhiteSpace(data.Roles))
            {
                parts.Add($"roles: {data.Roles}");
            }
            else
            {
                parts.Add("any signed-in user");
            }
        }

        if (parts.Count == 0)
            parts.Add("any signed-in user");

        return $"**Authorization:** Bearer access token required; {string.Join("; ", parts)}. Tenant staff only reach data of their own tenant.";
    }

    private static string Humanize(string name)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1]))
                builder.Append(' ').Append(char.ToLowerInvariant(c));
            else
                builder.Append(i == 0 ? c : char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}

public sealed class ApiVersionDocumentFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        swaggerDoc.Info.Description =
            "REST API of the Healthcare ERP. Canonical routes are versioned: /api/v1/... . The unversioned /api/... routes are " +
            "permanent aliases of v1 for existing clients. SignalR hubs are at /hubs/consultation and /hubs/notifications " +
            "(see docs/SignalR_Contract.md). Every error uses the ErrorResponse envelope with an UPPER_SNAKE_CASE code " +
            "(see docs/API_Error_Catalog.md).";

        var original = swaggerDoc.Paths.ToList();
        swaggerDoc.Paths.Clear();
        foreach (var (path, item) in original)
        {
            var versioned = path.StartsWith("/api/", StringComparison.Ordinal) ? ApiVersioning.CanonicalPrefix + path[4..] : path;
            swaggerDoc.Paths.Add(versioned, item);
        }
    }
}
