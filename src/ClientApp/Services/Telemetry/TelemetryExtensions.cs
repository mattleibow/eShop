using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace eShop.ClientApp.Services.Telemetry;

public static class TelemetryExtensions
{
    /// <summary>
    /// Sends logs, traces and metrics to the Aspire dashboard when the AppHost supplies an OTLP endpoint.
    /// </summary>
    public static MauiAppBuilder ConfigureTelemetry(this MauiAppBuilder builder)
    {
        // The AppHost passes the OTLP settings (endpoint, headers, service name) as environment variables.
        builder.Configuration.AddEnvironmentVariables();

        if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            return builder;
        }

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics.AddMeter(TracingHttpHandler.Name))
            .WithTracing(tracing => tracing.AddSource(TracingHttpHandler.Name))
            .UseOtlpExporter();

        // MAUI doesn't run hosted services, so create the providers when the app starts.
        builder.Services.TryAddEnumerable(ServiceDescriptor.Transient<IMauiInitializeService, TelemetryInitializer>());

        return builder;
    }

    private sealed class TelemetryInitializer : IMauiInitializeService
    {
        public void Initialize(IServiceProvider services)
        {
            services.GetService<MeterProvider>();
            services.GetService<TracerProvider>();
            services.GetService<LoggerProvider>();
        }
    }
}
