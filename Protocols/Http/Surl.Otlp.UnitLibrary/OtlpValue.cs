namespace Surl.Otlp;

/// <summary>
/// A typed attribute value (ADR-0212 decision 5): <c>string</c>, <c>int</c>, <c>double</c>, <c>bool</c>, <c>bytes</c> (text is
/// base64), <c>array</c>, <c>kvlist</c>, or <c>none</c> for an <c>AnyValue</c> with nothing set.
/// </summary>
/// <param name="Type">The type name.</param>
/// <param name="Text">The scalar's text (decimal, invariant, <c>true</c> or <c>false</c>, base64); empty for the rest.</param>
/// <param name="Items">The values of an <c>array</c>.</param>
/// <param name="Pairs">The pairs of a <c>kvlist</c>.</param>
public sealed record OtlpValue(string Type, string Text, IReadOnlyList<OtlpValue> Items, IReadOnlyList<OtlpAttribute> Pairs)
{
    /// <summary>The deepest a value may nest.</summary>
    public const int MaximumNesting = 64;

    /// <summary>An <c>AnyValue</c> with nothing set.</summary>
    public static OtlpValue None { get; } = new("none", string.Empty, [], []);

    /// <summary>A scalar value.</summary>
    /// <param name="type">The type name.</param>
    /// <param name="text">The text.</param>
    /// <returns>The value.</returns>
    public static OtlpValue Scalar(string type, string text) => new(type, text, [], []);

    /// <summary>An array value.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The value.</returns>
    public static OtlpValue Array(IReadOnlyList<OtlpValue> items) => new("array", string.Empty, items, []);

    /// <summary>A key-value list value.</summary>
    /// <param name="pairs">The pairs.</param>
    /// <returns>The value.</returns>
    public static OtlpValue KeyValueList(IReadOnlyList<OtlpAttribute> pairs) => new("kvlist", string.Empty, [], pairs);
}
