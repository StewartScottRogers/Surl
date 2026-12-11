namespace Surl.Otlp;

/// <summary>An event on a span.</summary>
/// <param name="Name">The name.</param>
/// <param name="TimeUnixNano">The time, Unix nanoseconds as decimal text.</param>
/// <param name="Attributes">The attributes.</param>
/// <param name="DroppedAttributesCount">The dropped-attribute count as sent.</param>
public sealed record OtlpSpanEvent(string Name, string TimeUnixNano, IReadOnlyList<OtlpAttribute> Attributes, uint DroppedAttributesCount);
