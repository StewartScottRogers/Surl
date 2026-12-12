namespace Surl.Otlp;

/// <summary>
/// One data point of a metric (ADR-0212 decision 5). A member that does not apply to the metric's type is empty text or an
/// empty list. Numbers are decimal text in the invariant culture; a double is its shortest round-trip text (<c>NaN</c>,
/// <c>Infinity</c> and <c>-Infinity</c> as such).
/// </summary>
/// <param name="Attributes">The point's attributes.</param>
/// <param name="StartTimeUnixNano">The start time in Unix nanoseconds, <c>0</c> when not sent.</param>
/// <param name="TimeUnixNano">The time in Unix nanoseconds, <c>0</c> when not sent.</param>
/// <param name="ValueType">For a gauge or sum point <c>int</c> or <c>double</c> (<c>none</c> when neither was sent); <c>none</c> for the other types.</param>
/// <param name="Value">The gauge or sum value; empty for the other types and when <paramref name="ValueType" /> is <c>none</c>.</param>
/// <param name="Count">The count of a histogram, exponential histogram or summary point (<c>0</c> when not sent); empty for a gauge or sum.</param>
/// <param name="Sum">The sum, empty when a histogram or exponential histogram point did not send one; <c>0</c> for a summary point that did not; empty for a gauge or sum.</param>
/// <param name="Minimum">The histogram's minimum, empty when not sent or for any other type.</param>
/// <param name="Maximum">The histogram's maximum, empty when not sent or for any other type.</param>
/// <param name="BucketCounts">The histogram's bucket counts.</param>
/// <param name="ExplicitBounds">The histogram's explicit bucket bounds.</param>
public sealed record OtlpDataPoint(
    IReadOnlyList<OtlpAttribute> Attributes,
    string StartTimeUnixNano,
    string TimeUnixNano,
    string ValueType,
    string Value,
    string Count,
    string Sum,
    string Minimum,
    string Maximum,
    IReadOnlyList<string> BucketCounts,
    IReadOnlyList<string> ExplicitBounds);
