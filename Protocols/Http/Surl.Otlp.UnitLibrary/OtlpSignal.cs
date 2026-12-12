namespace Surl.Otlp;

/// <summary>The three signals OTLP/HTTP carries, each on its own path.</summary>
public enum OtlpSignal
{
    /// <summary><c>/v1/traces</c>.</summary>
    Traces,

    /// <summary><c>/v1/metrics</c>.</summary>
    Metrics,

    /// <summary><c>/v1/logs</c>.</summary>
    Logs,
}
