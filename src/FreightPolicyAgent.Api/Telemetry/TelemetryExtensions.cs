using FreightPolicyAgent.Infrastructure.Telemetry;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace FreightPolicyAgent.Api.Telemetry;

public static class TelemetryExtensions
{
    /// <summary>
    /// Traces, metrics and logs over OTLP. Nothing is exported unless OTEL_EXPORTER_OTLP_ENDPOINT is set
    /// (launchSettings.json points it to the local Aspire dashboard).
    /// </summary>
    public static WebApplicationBuilder AddFreightTelemetry(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Model spans of Semantic Kernel are experimental and off by default. Its other switch,
        // EnableOTelDiagnosticsSensitive, adds prompts, answers and tool arguments: it stays off.
        // Must run before the first use of Semantic Kernel, which reads the switch once.
        AppContext.SetSwitch("Microsoft.SemanticKernel.Experimental.GenAI.EnableOTelDiagnostics", true);

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("freight-policy-agent"))
            .WithTracing(tracing => tracing
                .AddSource(FreightTelemetry.SourceName)
                .AddSource("Microsoft.SemanticKernel*")
                .AddAspNetCoreInstrumentation(options => options.Filter = context => context.Request.Path != "/health")
                .AddHttpClientInstrumentation()
                .AddProcessor(new RedactSpanErrorProcessor()))
            .WithMetrics(metrics => metrics
                .AddMeter(FreightTelemetry.SourceName)
                .AddMeter("Microsoft.SemanticKernel*")
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation())
            .WithLogging(
                logging => logging.AddProcessor(new RedactLogExceptionProcessor()),
                options => options.IncludeFormattedMessage = true);

        builder.Logging.AddFreightLogExportFilter();

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            telemetry.UseOtlpExporter();
        }

        return builder;
    }

    /// <summary>
    /// Semantic Kernel logs exception messages (Error) and full prompts and arguments (Trace). They stay in the console
    /// but are not exported; ToolCallFilter logs a safe version of tool failures.
    /// </summary>
    public static ILoggingBuilder AddFreightLogExportFilter(this ILoggingBuilder logging) =>
        logging.AddFilter<OpenTelemetryLoggerProvider>("Microsoft.SemanticKernel", LogLevel.None);
}
