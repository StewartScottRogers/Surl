using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Otlp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--otlp-receiver</c> and <c>--otlp-path-prefix</c> (ADR-0212 decision 2, BL-2646): one receiver over one
/// <see cref="OtlpTelemetryStore"/>, which the HTTP, HTTP/2 and HTTP/3 servers share and the <c>otlp</c> store reads. It keeps
/// memory only and is behind the login, so it writes no warning.
/// </summary>
internal static class OtlpComposition
{
    /// <summary>Makes the instance's telemetry store and the receiver over it.</summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="timeProvider">The clock that stamps each export when it is received.</param>
    /// <param name="events">Where the store publishes its changes.</param>
    /// <returns>Both, or <see langword="null"/> for each when <c>--otlp-receiver</c> was not given.</returns>
    internal static (OtlpTelemetryStore? Telemetry, OtlpReceiver? Receiver) Compose(
        SurlCommandLine commandLine, TimeProvider timeProvider, ISurlEventPublisher events)
    {
        if (!commandLine.OtlpReceiver)
        {
            return (null, null);
        }

        var telemetry = new OtlpTelemetryStore(timeProvider, events);

        return (telemetry, new OtlpReceiver(telemetry, commandLine.OtlpPathPrefix ?? string.Empty));
    }
}
