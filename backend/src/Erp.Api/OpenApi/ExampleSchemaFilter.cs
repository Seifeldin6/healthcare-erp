using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Erp.SharedKernel.Responses;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Erp.Api.OpenApi;

// Gives every request and response object schema a realistic example built from its CLR type, so frontend teams (and
// generated clients) start from valid payloads instead of "string" placeholders.
public sealed class ExampleSchemaFilter : ISchemaFilter
{
    private const int MaxDepth = 4;

    private static readonly Guid SampleId = Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6");

    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema concrete || concrete.Example is not null)
            return;

        var type = Nullable.GetUnderlyingType(context.Type) ?? context.Type;
        if (type == typeof(ErrorResponse))
        {
            concrete.Example = new JsonObject
            {
                ["success"] = false,
                ["statusCode"] = 409,
                ["code"] = "INVALID_STATUS_TRANSITION",
                ["message"] = "Cannot check in booking in status 'Cancelled'.",
                ["errors"] = null,
                ["traceId"] = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
            };
            return;
        }

        if (!IsComplexObject(type))
            return;

        concrete.Example = Build(type, 0, null);
    }

    private static bool IsComplexObject(Type type)
        => type.IsClass && type != typeof(string) && type != typeof(object) && !typeof(IEnumerable).IsAssignableFrom(type);

    private static JsonNode? Build(Type type, int depth, string? propertyName)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (type == typeof(string))
            return JsonValue.Create(StringExample(propertyName));
        if (type == typeof(Guid))
            return JsonValue.Create(SampleId);
        if (type == typeof(DateTimeOffset) || type == typeof(DateTime))
            return JsonValue.Create("2026-01-15T09:30:00Z");
        if (type == typeof(bool))
            return JsonValue.Create(false);
        if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(uint))
            return JsonValue.Create(1);
        if (type == typeof(decimal) || type == typeof(double) || type == typeof(float))
            return JsonValue.Create(120.5);
        if (type == typeof(JsonElement) || type == typeof(JsonNode) || type == typeof(object))
            return new JsonObject();
        if (type == typeof(DateOnly))
            return JsonValue.Create("1988-06-20");
        if (type == typeof(TimeSpan))
            return JsonValue.Create("00:30:00");

        if (type.IsEnum)
        {
            var names = Enum.GetNames(type);
            return names.Length == 0 ? null : JsonValue.Create(names[0]);
        }

        if (depth >= MaxDepth)
            return null;

        if (type.IsArray)
            return new JsonArray(Build(type.GetElementType()!, depth + 1, propertyName));

        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            var arguments = type.GetGenericArguments();
            if (typeof(IDictionary).IsAssignableFrom(type) || definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
                return new JsonObject();
            if (typeof(IEnumerable).IsAssignableFrom(type) && arguments.Length == 1)
                return new JsonArray(Build(arguments[0], depth + 1, propertyName));
        }

        var result = new JsonObject();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<JsonIgnoreAttribute>() is not null)
                continue;

            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            result[name] = Build(property.PropertyType, depth + 1, name);
        }

        return result;
    }

    private static string StringExample(string? propertyName) => propertyName switch
    {
        null => "string",
        var n when n.Contains("email", StringComparison.OrdinalIgnoreCase) => "user@example.com",
        var n when n.Contains("password", StringComparison.OrdinalIgnoreCase) => "Password123!",
        var n when n.Contains("phone", StringComparison.OrdinalIgnoreCase) => "+201012345678",
        var n when n.Contains("nationalId", StringComparison.OrdinalIgnoreCase) => "29001011234567",
        var n when n.Contains("fullName", StringComparison.OrdinalIgnoreCase) || n is "patientName" or "doctorName" => "Jane Doe",
        var n when n.Contains("token", StringComparison.OrdinalIgnoreCase) => "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
        var n when n.Contains("currency", StringComparison.OrdinalIgnoreCase) => "EGP",
        var n when n.Contains("cursor", StringComparison.OrdinalIgnoreCase) => "opaque-cursor-from-previous-page",
        var n when n.Contains("idempotency", StringComparison.OrdinalIgnoreCase) => "3f2c1d4e-op-0001",
        var n when n.Contains("code", StringComparison.OrdinalIgnoreCase) => "482913",
        var n => $"{n} sample"
    };
}
