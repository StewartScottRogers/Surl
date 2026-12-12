namespace Surl.Otlp;

/// <summary>
/// The metrics messages as field-number tables, from opentelemetry-proto: <c>metrics_service.proto</c> (request 1 = resource_metrics),
/// <c>metrics.proto</c> (ResourceMetrics, ScopeMetrics, Metric, Gauge, Sum, Histogram, ExponentialHistogram, Summary, the four
/// data point messages, Exemplar), <c>resource.proto</c> and <c>common.proto</c>. A field ADR-0212 decision 5 drops is checked
/// for its wire type and range and then discarded.
/// </summary>
internal static class ProtobufMetricSchemas
{
    private static readonly ProtobufSchema<DroppedMessage> Exemplar = new(new()
    {
        [2] = ProtobufChecks.Fixed64, // time_unix_nano
        [3] = ProtobufChecks.Fixed64, // as_double
        [4] = (_, field) => OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.SpanIdBytes, true),
        [5] = (_, field) => OtlpIds.FromBytes(field.ReadBytes().Span, OtlpIds.TraceIdBytes, true),
        [6] = ProtobufChecks.Fixed64, // as_int
        [7] = (_, field) => ProtobufValues.ReadKeyValue(field.ReadBytes(), 1), // filtered_attributes
    });

    private static readonly ProtobufSchema<DroppedMessage> Buckets = new(new()
    {
        [1] = ProtobufChecks.Varint, // offset
        [2] = ProtobufChecks.PackedVarints, // bucket_counts
    });

    private static readonly ProtobufSchema<DroppedMessage> ValueAtQuantile = new(new()
    {
        [1] = ProtobufChecks.Fixed64, // quantile
        [2] = ProtobufChecks.Fixed64, // value
    });

    private static readonly ProtobufSchema<DataPointBuilder> NumberPoint = new(new()
    {
        [2] = (target, field) => target.StartTimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [3] = (target, field) => target.TimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [4] = (target, field) => target.SetNumber("double", NumberText.OfDoubleBits(field.ReadFixed64())),
        [5] = (_, field) => Exemplar.Read(field.ReadBytes()),
        [6] = (target, field) => target.SetNumber("int", NumberText.OfSignedBits(field.ReadFixed64())),
        [7] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
        [8] = ProtobufChecks.Varint, // flags
    });

    private static readonly ProtobufSchema<DataPointBuilder> HistogramPoint = new(new()
    {
        [2] = (target, field) => target.StartTimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [3] = (target, field) => target.TimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [4] = (target, field) => target.Count = NumberText.Of(field.ReadFixed64()),
        [5] = (target, field) => target.Sum = NumberText.OfDoubleBits(field.ReadFixed64()),
        [6] = (target, field) => target.BucketCounts.AddRange(ProtobufChecks.ReadFixed64s(field).Select(NumberText.Of)),
        [7] = (target, field) => target.ExplicitBounds.AddRange(ProtobufChecks.ReadFixed64s(field).Select(NumberText.OfDoubleBits)),
        [8] = (_, field) => Exemplar.Read(field.ReadBytes()),
        [9] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
        [10] = ProtobufChecks.Varint, // flags
        [11] = (target, field) => target.Minimum = NumberText.OfDoubleBits(field.ReadFixed64()),
        [12] = (target, field) => target.Maximum = NumberText.OfDoubleBits(field.ReadFixed64()),
    });

    private static readonly ProtobufSchema<DataPointBuilder> ExponentialHistogramPoint = new(new()
    {
        [1] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
        [2] = (target, field) => target.StartTimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [3] = (target, field) => target.TimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [4] = (target, field) => target.Count = NumberText.Of(field.ReadFixed64()),
        [5] = (target, field) => target.Sum = NumberText.OfDoubleBits(field.ReadFixed64()),
        [6] = ProtobufChecks.Varint, // scale
        [7] = ProtobufChecks.Fixed64, // zero_count
        [8] = (_, field) => Buckets.Read(field.ReadBytes()), // positive
        [9] = (_, field) => Buckets.Read(field.ReadBytes()), // negative
        [10] = ProtobufChecks.Varint, // flags
        [11] = (_, field) => Exemplar.Read(field.ReadBytes()),
        [12] = ProtobufChecks.Fixed64, // min
        [13] = ProtobufChecks.Fixed64, // max
        [14] = ProtobufChecks.Fixed64, // zero_threshold
    });

    private static readonly ProtobufSchema<DataPointBuilder> SummaryPoint = new(new()
    {
        [2] = (target, field) => target.StartTimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [3] = (target, field) => target.TimeUnixNano = NumberText.Of(field.ReadFixed64()),
        [4] = (target, field) => target.Count = NumberText.Of(field.ReadFixed64()),
        [5] = (target, field) => target.Sum = NumberText.OfDoubleBits(field.ReadFixed64()),
        [6] = (_, field) => ValueAtQuantile.Read(field.ReadBytes()),
        [7] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
        [8] = ProtobufChecks.Varint, // flags
    });

    private static readonly ProtobufSchema<MetricDataBuilder> Gauge = new(new()
    {
        [1] = (target, field) => target.Points.Add(NumberPoint.Read(field.ReadBytes())),
    });

    private static readonly ProtobufSchema<MetricDataBuilder> Sum = new(new()
    {
        [1] = (target, field) => target.Points.Add(NumberPoint.Read(field.ReadBytes())),
        [2] = (target, field) => target.Temporality = OtlpEnumNames.AggregationTemporality(field.ReadVarint()),
        [3] = (target, field) => target.Monotonic = field.ReadVarint() != 0,
    });

    private static readonly ProtobufSchema<MetricDataBuilder> Histogram = new(new()
    {
        [1] = (target, field) => target.Points.Add(HistogramPoint.Read(field.ReadBytes())),
        [2] = (target, field) => target.Temporality = OtlpEnumNames.AggregationTemporality(field.ReadVarint()),
    });

    private static readonly ProtobufSchema<MetricDataBuilder> ExponentialHistogram = new(new()
    {
        [1] = (target, field) => target.Points.Add(ExponentialHistogramPoint.Read(field.ReadBytes())),
        [2] = (target, field) => target.Temporality = OtlpEnumNames.AggregationTemporality(field.ReadVarint()),
    });

    private static readonly ProtobufSchema<MetricDataBuilder> Summary = new(new()
    {
        [1] = (target, field) => target.Points.Add(SummaryPoint.Read(field.ReadBytes())),
    });

    private static readonly ProtobufSchema<MetricBuilder> Metric = new(new()
    {
        [1] = (target, field) => target.Name = field.ReadString(),
        [2] = (target, field) => target.Description = field.ReadString(),
        [3] = (target, field) => target.Unit = field.ReadString(),
        [5] = (target, field) => target.SetData("gauge", Gauge.Read(field.ReadBytes())),
        [7] = (target, field) => target.SetData("sum", Sum.Read(field.ReadBytes())),
        [9] = (target, field) => target.SetData("histogram", Histogram.Read(field.ReadBytes())),
        [10] = (target, field) => target.SetData("exponential_histogram", ExponentialHistogram.Read(field.ReadBytes())),
        [11] = (target, field) => target.SetData("summary", Summary.Read(field.ReadBytes())),
    });

    private static readonly ProtobufSchema<ResourceBuilder> Resource = new(new()
    {
        [1] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
    });

    private static readonly ProtobufSchema<ScopeBuilder> Scope = new(new()
    {
        [1] = (target, field) => target.Name = field.ReadString(),
        [2] = (target, field) => target.Version = field.ReadString(),
        [3] = (target, field) => target.Attributes.Add(ProtobufValues.ReadKeyValue(field.ReadBytes(), 1)),
    });

    private static readonly ProtobufSchema<ScopeMetricsBuilder> ScopeMetrics = new(new()
    {
        [1] = (target, field) => target.Scope = Scope.Read(field.ReadBytes()),
        [2] = (target, field) => target.Metrics.Add(Metric.Read(field.ReadBytes())),
    });

    private static readonly ProtobufSchema<ResourceMetricsBuilder> ResourceMetrics = new(new()
    {
        [1] = (target, field) => target.Resource = Resource.Read(field.ReadBytes()),
        [2] = (target, field) => target.ScopeMetrics.Add(ScopeMetrics.Read(field.ReadBytes())),
    });

    /// <summary>The <c>ExportMetricsServiceRequest</c>.</summary>
    public static readonly ProtobufSchema<ExportMetricsBuilder> Export = new(new()
    {
        [1] = (target, field) => target.ResourceMetrics.Add(ResourceMetrics.Read(field.ReadBytes())),
    });
}
