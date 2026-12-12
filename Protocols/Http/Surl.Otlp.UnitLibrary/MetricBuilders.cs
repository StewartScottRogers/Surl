namespace Surl.Otlp;

/// <summary>A message that is decoded for correctness and then dropped (exemplars, exponential histogram buckets, quantile values).</summary>
internal sealed class DroppedMessage
{
}

internal sealed class DataPointBuilder
{
    public List<OtlpAttribute> Attributes { get; } = [];

    public string StartTimeUnixNano { get; set; } = "0";

    public string TimeUnixNano { get; set; } = "0";

    public string ValueType { get; private set; } = "none";

    public string Value { get; private set; } = string.Empty;

    public string? Count { get; set; }

    public string? Sum { get; set; }

    public string Minimum { get; set; } = string.Empty;

    public string Maximum { get; set; } = string.Empty;

    public List<string> BucketCounts { get; } = [];

    public List<string> ExplicitBounds { get; } = [];

    /// <summary>Sets the gauge or sum value; the last one sent wins, as for a protobuf <c>oneof</c>.</summary>
    public void SetNumber(string valueType, string value)
    {
        ValueType = valueType;
        Value = value;
    }

    public OtlpDataPoint Build(string metricType) => new(
        Attributes,
        StartTimeUnixNano,
        TimeUnixNano,
        ValueType,
        Value,
        Count ?? (metricType is "histogram" or "exponential_histogram" or "summary" ? "0" : string.Empty),
        Sum ?? (metricType == "summary" ? "0" : string.Empty),
        Minimum,
        Maximum,
        BucketCounts,
        ExplicitBounds);
}

internal sealed class MetricDataBuilder
{
    public List<DataPointBuilder> Points { get; } = [];

    public string? Temporality { get; set; }

    public bool Monotonic { get; set; }
}

internal sealed class MetricBuilder
{
    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public string Type { get; private set; } = "none";

    public MetricDataBuilder Data { get; private set; } = new();

    /// <summary>Sets the data; the last <c>oneof</c> member sent wins and replaces an earlier one whole.</summary>
    public void SetData(string type, MetricDataBuilder data)
    {
        Type = type;
        Data = data;
    }

    public OtlpMetric Build(ResourceBuilder resource, ScopeBuilder scope) => new(
        Name,
        Description,
        Unit,
        Type,
        Type is "sum" or "histogram" or "exponential_histogram" ? Data.Temporality ?? "unspecified" : string.Empty,
        Data.Monotonic,
        [.. Data.Points.Select(point => point.Build(Type))],
        resource.Attributes,
        scope.Name,
        scope.Version,
        scope.Attributes);
}

internal sealed class ScopeMetricsBuilder
{
    public ScopeBuilder Scope { get; set; } = new();

    public List<MetricBuilder> Metrics { get; } = [];
}

internal sealed class ResourceMetricsBuilder
{
    public ResourceBuilder Resource { get; set; } = new();

    public List<ScopeMetricsBuilder> ScopeMetrics { get; } = [];
}

internal sealed class ExportMetricsBuilder
{
    public List<ResourceMetricsBuilder> ResourceMetrics { get; } = [];

    public IReadOnlyList<OtlpMetric> Build() =>
    [
        .. ResourceMetrics.SelectMany(resourceMetrics => resourceMetrics.ScopeMetrics.SelectMany(
            scopeMetrics => scopeMetrics.Metrics.Select(metric => metric.Build(resourceMetrics.Resource, scopeMetrics.Scope)))),
    ];
}
