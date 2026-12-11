namespace Surl.Otlp;

/// <summary>
/// The metrics messages as camelCase member tables (OTLP's JSON mapping; snake_case names are read as camelCase). A member
/// ADR-0212 decision 5 drops is checked for its JSON kind and range and then discarded.
/// </summary>
internal static class JsonMetricSchemas
{
    private static readonly JsonSchema<DroppedMessage> Exemplar = new(new()
    {
        ["filteredAttributes"] = (_, value) => JsonAnyValues.ReadAttributes(value, []),
        ["timeUnixNano"] = JsonChecks.UInt64,
        ["asDouble"] = JsonChecks.Double,
        ["asInt"] = JsonChecks.Int64,
        ["spanId"] = (_, value) => OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.SpanIdBytes, true),
        ["traceId"] = (_, value) => OtlpIds.FromHex(JsonValues.ReadString(value), OtlpIds.TraceIdBytes, true),
    });

    private static readonly JsonSchema<DroppedMessage> Buckets = new(new()
    {
        ["offset"] = JsonChecks.Int64,
        ["bucketCounts"] = (_, value) => JsonValues.ReadTexts(value, [], JsonValues.ReadUInt64Text),
    });

    private static readonly JsonSchema<DroppedMessage> ValueAtQuantile = new(new()
    {
        ["quantile"] = JsonChecks.Double,
        ["value"] = JsonChecks.Double,
    });

    private static readonly JsonSchema<DataPointBuilder> NumberPoint = new(new()
    {
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
        ["startTimeUnixNano"] = (target, value) => target.StartTimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["timeUnixNano"] = (target, value) => target.TimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["asDouble"] = (target, value) => target.SetNumber("double", JsonValues.ReadDoubleText(value)),
        ["asInt"] = (target, value) => target.SetNumber("int", JsonValues.ReadInt64Text(value)),
        ["exemplars"] = (_, value) => Exemplar.ReadEach(value, []),
        ["flags"] = JsonChecks.UInt32,
    });

    private static readonly JsonSchema<DataPointBuilder> HistogramPoint = new(new()
    {
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
        ["startTimeUnixNano"] = (target, value) => target.StartTimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["timeUnixNano"] = (target, value) => target.TimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["count"] = (target, value) => target.Count = JsonValues.ReadUInt64Text(value),
        ["sum"] = (target, value) => target.Sum = JsonValues.ReadDoubleText(value),
        ["bucketCounts"] = (target, value) => JsonValues.ReadTexts(value, target.BucketCounts, JsonValues.ReadUInt64Text),
        ["explicitBounds"] = (target, value) => JsonValues.ReadTexts(value, target.ExplicitBounds, JsonValues.ReadDoubleText),
        ["exemplars"] = (_, value) => Exemplar.ReadEach(value, []),
        ["flags"] = JsonChecks.UInt32,
        ["min"] = (target, value) => target.Minimum = JsonValues.ReadDoubleText(value),
        ["max"] = (target, value) => target.Maximum = JsonValues.ReadDoubleText(value),
    });

    private static readonly JsonSchema<DataPointBuilder> ExponentialHistogramPoint = new(new()
    {
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
        ["startTimeUnixNano"] = (target, value) => target.StartTimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["timeUnixNano"] = (target, value) => target.TimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["count"] = (target, value) => target.Count = JsonValues.ReadUInt64Text(value),
        ["sum"] = (target, value) => target.Sum = JsonValues.ReadDoubleText(value),
        ["scale"] = JsonChecks.Int64,
        ["zeroCount"] = JsonChecks.UInt64,
        ["positive"] = (_, value) => Buckets.Read(value),
        ["negative"] = (_, value) => Buckets.Read(value),
        ["flags"] = JsonChecks.UInt32,
        ["exemplars"] = (_, value) => Exemplar.ReadEach(value, []),
        ["min"] = JsonChecks.Double,
        ["max"] = JsonChecks.Double,
        ["zeroThreshold"] = JsonChecks.Double,
    });

    private static readonly JsonSchema<DataPointBuilder> SummaryPoint = new(new()
    {
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
        ["startTimeUnixNano"] = (target, value) => target.StartTimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["timeUnixNano"] = (target, value) => target.TimeUnixNano = JsonValues.ReadUInt64Text(value),
        ["count"] = (target, value) => target.Count = JsonValues.ReadUInt64Text(value),
        ["sum"] = (target, value) => target.Sum = JsonValues.ReadDoubleText(value),
        ["quantileValues"] = (_, value) => ValueAtQuantile.ReadEach(value, []),
        ["flags"] = JsonChecks.UInt32,
    });

    private static readonly JsonSchema<MetricDataBuilder> Gauge = new(new()
    {
        ["dataPoints"] = (target, value) => NumberPoint.ReadEach(value, target.Points),
    });

    private static readonly JsonSchema<MetricDataBuilder> Sum = new(new()
    {
        ["dataPoints"] = (target, value) => NumberPoint.ReadEach(value, target.Points),
        ["aggregationTemporality"] = (target, value) => target.Temporality = OtlpEnumNames.AggregationTemporality(JsonValues.ReadEnum(value)),
        ["isMonotonic"] = (target, value) => target.Monotonic = JsonValues.ReadBool(value),
    });

    private static readonly JsonSchema<MetricDataBuilder> Histogram = new(new()
    {
        ["dataPoints"] = (target, value) => HistogramPoint.ReadEach(value, target.Points),
        ["aggregationTemporality"] = (target, value) => target.Temporality = OtlpEnumNames.AggregationTemporality(JsonValues.ReadEnum(value)),
    });

    private static readonly JsonSchema<MetricDataBuilder> ExponentialHistogram = new(new()
    {
        ["dataPoints"] = (target, value) => ExponentialHistogramPoint.ReadEach(value, target.Points),
        ["aggregationTemporality"] = (target, value) => target.Temporality = OtlpEnumNames.AggregationTemporality(JsonValues.ReadEnum(value)),
    });

    private static readonly JsonSchema<MetricDataBuilder> Summary = new(new()
    {
        ["dataPoints"] = (target, value) => SummaryPoint.ReadEach(value, target.Points),
    });

    private static readonly JsonSchema<MetricBuilder> Metric = new(new()
    {
        ["name"] = (target, value) => target.Name = JsonValues.ReadString(value),
        ["description"] = (target, value) => target.Description = JsonValues.ReadString(value),
        ["unit"] = (target, value) => target.Unit = JsonValues.ReadString(value),
        ["gauge"] = (target, value) => target.SetData("gauge", Gauge.Read(value)),
        ["sum"] = (target, value) => target.SetData("sum", Sum.Read(value)),
        ["histogram"] = (target, value) => target.SetData("histogram", Histogram.Read(value)),
        ["exponentialHistogram"] = (target, value) => target.SetData("exponential_histogram", ExponentialHistogram.Read(value)),
        ["summary"] = (target, value) => target.SetData("summary", Summary.Read(value)),
    });

    private static readonly JsonSchema<ResourceBuilder> Resource = new(new()
    {
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
    });

    private static readonly JsonSchema<ScopeBuilder> Scope = new(new()
    {
        ["name"] = (target, value) => target.Name = JsonValues.ReadString(value),
        ["version"] = (target, value) => target.Version = JsonValues.ReadString(value),
        ["attributes"] = (target, value) => JsonAnyValues.ReadAttributes(value, target.Attributes),
    });

    private static readonly JsonSchema<ScopeMetricsBuilder> ScopeMetrics = new(new()
    {
        ["scope"] = (target, value) => target.Scope = Scope.Read(value),
        ["metrics"] = (target, value) => Metric.ReadEach(value, target.Metrics),
    });

    private static readonly JsonSchema<ResourceMetricsBuilder> ResourceMetrics = new(new()
    {
        ["resource"] = (target, value) => target.Resource = Resource.Read(value),
        ["scopeMetrics"] = (target, value) => ScopeMetrics.ReadEach(value, target.ScopeMetrics),
    });

    /// <summary>The <c>ExportMetricsServiceRequest</c>.</summary>
    public static readonly JsonSchema<ExportMetricsBuilder> Export = new(new()
    {
        ["resourceMetrics"] = (target, value) => ResourceMetrics.ReadEach(value, target.ResourceMetrics),
    });
}
