using System.Diagnostics;
using Erp.SharedKernel.Observability;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Erp.Api.Observability;

public sealed class TelemetryOptions
{
    public const string SectionName = "Telemetry";

    // OTLP endpoint of the local collector, for example http://otel-collector:4317. Empty turns tracing and metrics off.
    public string? OtlpEndpoint { get; set; }

    // Grpc or HttpProtobuf.
    public string OtlpProtocol { get; set; } = "Grpc";

    public string ServiceName { get; set; } = "healthcare-erp-api";

    // Share of new traces kept (0 to 1); a request inherits its caller's decision.
    public double SampleRatio { get; set; } = 1.0;
}

// Tracing and metrics for HTTP requests, database commands (Npgsql under EF Core), SignalR hub methods, the outbox and
// background jobs, exported over OTLP when Telemetry:OtlpEndpoint is set. Spans carry route templates, never raw paths
// or query strings, and no patient data (see TelemetryRedactionProcessor).
public static class TelemetrySetup
{
    // Framework sources: Npgsql commands, and SignalR hub method invocations (.NET 9).
    private static readonly string[] TraceSources = [ErpTelemetry.Name, "Npgsql", "Microsoft.AspNetCore.SignalR.Server"];

    private static readonly string[] Meters =
    [
        ErpTelemetry.Name,
        "Npgsql",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Server.Kestrel",
        "Microsoft.AspNetCore.Http.Connections",
        "Microsoft.AspNetCore.Routing",
        "Microsoft.AspNetCore.Diagnostics",
        "Microsoft.AspNetCore.RateLimiting",
        "System.Runtime"
    ];

    public static IServiceCollection AddErpTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(TelemetryOptions.SectionName).Get<TelemetryOptions>() ?? new TelemetryOptions();
        if (string.IsNullOrWhiteSpace(options.OtlpEndpoint))
            return services;

        if (!Uri.TryCreate(options.OtlpEndpoint, UriKind.Absolute, out var endpoint))
            throw new InvalidOperationException("Telemetry:OtlpEndpoint must be an absolute URL.");
        if (options.SampleRatio is < 0 or > 1)
            throw new InvalidOperationException("Telemetry:SampleRatio must be between 0 and 1.");
        var protocol = string.Equals(options.OtlpProtocol, "HttpProtobuf", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.HttpProtobuf
            : OtlpExportProtocol.Grpc;

        void Exporter(OtlpExporterOptions exporter)
        {
            exporter.Endpoint = endpoint;
            exporter.Protocol = protocol;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(options.ServiceName, serviceInstanceId: Environment.MachineName))
            .WithTracing(tracing => tracing
                .SetSampler(new ParentBasedSampler(new RootClientSpanFilter(new TraceIdRatioBasedSampler(options.SampleRatio))))
                .AddAspNetCoreInstrumentation(aspNet =>
                {
                    aspNet.Filter = context => !context.Request.Path.StartsWithSegments("/health");
                    aspNet.RecordException = false;
                })
                .AddSource(TraceSources)
                .AddProcessor(new TelemetryRedactionProcessor())
                .AddOtlpExporter(Exporter))
            .WithMetrics(metrics => metrics
                .AddMeter(Meters)
                .AddOtlpExporter(Exporter));

        return services;
    }
}

// Database commands outside any request, job or outbox span (for example the outbox poll every few seconds) would each be
// a trace of their own; they are dropped, everything else follows the configured ratio.
public sealed class RootClientSpanFilter : Sampler
{
    private readonly Sampler _inner;

    public RootClientSpanFilter(Sampler inner)
    {
        _inner = inner;
        Description = $"RootClientSpanFilter({inner.Description})";
    }

    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters)
        => samplingParameters.Kind == ActivityKind.Client
            ? new SamplingResult(SamplingDecision.Drop)
            : _inner.ShouldSample(samplingParameters);
}

// Removes tags that can hold identifiers or free text: raw URL paths and query strings (route templates stay in
// http.route and the span name), the database connection string, and exception messages. SQL text stays: commands are
// parameterized, so values never appear in it.
public sealed class TelemetryRedactionProcessor : BaseProcessor<Activity>
{
    private static readonly string[] RemovedTags =
    [
        "url.path", "url.query", "url.full", "http.target", "http.url",
        "db.connection_string", "exception.message", "exception.stacktrace"
    ];

    public override void OnEnd(Activity data)
    {
        foreach (var tag in RemovedTags)
        {
            if (data.GetTagItem(tag) is not null)
                data.SetTag(tag, null);
        }

        // The application's own spans describe errors by exception type only; framework descriptions may quote a message.
        if (data.Status == ActivityStatusCode.Error && !string.IsNullOrEmpty(data.StatusDescription) && data.Source.Name != ErpTelemetry.Name)
            data.SetStatus(ActivityStatusCode.Error);
    }
}
