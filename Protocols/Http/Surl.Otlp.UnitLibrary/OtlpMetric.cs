namespace Surl.Otlp;

/// <summary>One metric with the resource and scope it arrived under (ADR-0212 decision 5).</summary>
/// <param name="Name">The name.</param>
/// <param name="Description">The description.</param>
/// <param name="Unit">The unit.</param>
/// <param name="Type">The data type: <c>gauge</c>, <c>sum</c>, <c>histogram</c>, <c>exponential_histogram</c>, <c>summary</c>, or <c>none</c> when the metric carries no data.</param>
/// <param name="AggregationTemporality">For a sum, histogram or exponential histogram: <c>unspecified</c>, <c>delta</c> or <c>cumulative</c>; empty for the other types.</param>
/// <param name="IsMonotonic">Whether a sum is monotonic; false for every other type.</param>
/// <param name="DataPoints">The data points.</param>
/// <param name="ResourceAttributes">The resource's attributes.</param>
/// <param name="ScopeName">The scope's name.</param>
/// <param name="ScopeVersion">The scope's version.</param>
/// <param name="ScopeAttributes">The scope's attributes.</param>
public sealed record OtlpMetric(
    string Name,
    string Description,
    string Unit,
    string Type,
    string AggregationTemporality,
    bool IsMonotonic,
    IReadOnlyList<OtlpDataPoint> DataPoints,
    IReadOnlyList<OtlpAttribute> ResourceAttributes,
    string ScopeName,
    string ScopeVersion,
    IReadOnlyList<OtlpAttribute> ScopeAttributes);
