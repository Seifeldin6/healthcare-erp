using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Erp.SharedKernel.Messaging;

internal static class IntegrationEventSerializer
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };
    private static readonly ConcurrentDictionary<string, Type?> Types = new();

    public static string TypeName(Type type) => $"{type.FullName}, {type.Assembly.GetName().Name}";

    public static string Serialize(IntegrationEvent integrationEvent)
        => JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), Options);

    // Only types deriving from IntegrationEvent are ever materialized from stored messages.
    public static IntegrationEvent Deserialize(string eventType, string payload)
    {
        var type = Types.GetOrAdd(eventType, name =>
        {
            var resolved = Type.GetType(name, throwOnError: false);
            return resolved is not null && resolved.IsAssignableTo(typeof(IntegrationEvent)) ? resolved : null;
        }) ?? throw new InvalidOperationException($"Unknown integration event type '{eventType}'.");

        return (IntegrationEvent)(JsonSerializer.Deserialize(payload, type, Options)
            ?? throw new InvalidOperationException($"Integration event '{eventType}' has an empty payload."));
    }
}
