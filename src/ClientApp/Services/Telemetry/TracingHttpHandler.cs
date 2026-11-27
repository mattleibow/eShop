#nullable enable
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace eShop.ClientApp.Services.Telemetry;

/// <summary>
/// Traces outgoing HTTP requests and propagates the trace context to the services.
/// </summary>
/// <remarks>
/// The native handlers (NSUrlSessionHandler and AndroidMessageHandler) bypass the .NET HTTP diagnostics, so without this
/// handler the app records no HTTP spans and its requests don't join the services' traces.
/// </remarks>
public sealed class TracingHttpHandler : DelegatingHandler
{
    public const string Name = "eShop.ClientApp.Http";

    private static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);
    private static readonly Histogram<double> RequestDuration = Meter.CreateHistogram<double>(
        "http.client.request.duration", "s", "Duration of HTTP client requests.");

    public TracingHttpHandler(HttpMessageHandler innerHandler)
        : base(innerHandler)
    {
    }

    /// <summary>
    /// Wraps <paramref name="innerHandler"/>, or a default handler when it's null.
    /// </summary>
    public static HttpMessageHandler Create(HttpMessageHandler? innerHandler = null) =>
        new TracingHttpHandler(innerHandler ?? new HttpClientHandler());

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var method = request.Method.Method;
        var uri = request.RequestUri;

        using var activity = Source.StartActivity(method, ActivityKind.Client);
        if (activity is not null)
        {
            activity.SetTag("http.request.method", method);
            if (uri is not null)
            {
                activity.SetTag("url.full", uri.GetLeftPart(UriPartial.Path));
                activity.SetTag("server.address", uri.Host);
                activity.SetTag("server.port", uri.Port);
            }

            DistributedContextPropagator.Current.Inject(activity, request, static (carrier, name, value) =>
            {
                var message = (HttpRequestMessage)carrier!;
                message.Headers.Remove(name);
                message.Headers.TryAddWithoutValidation(name, value);
            });
        }

        var tags = new TagList
        {
            { "http.request.method", method },
            { "server.address", uri?.Host },
        };

        var start = Stopwatch.GetTimestamp();
        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

            var statusCode = (int)response.StatusCode;
            tags.Add("http.response.status_code", statusCode);
            activity?.SetTag("http.response.status_code", statusCode);
            if (statusCode >= 400)
            {
                activity?.SetStatus(ActivityStatusCode.Error);
                activity?.SetTag("error.type", statusCode.ToString());
            }

            return response;
        }
        catch (Exception ex)
        {
            tags.Add("error.type", ex.GetType().FullName);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.SetTag("error.type", ex.GetType().FullName);
            throw;
        }
        finally
        {
            RequestDuration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds, tags);
        }
    }
}
