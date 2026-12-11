namespace Surl.Otlp;

/// <summary>One attribute: a key and a typed value.</summary>
/// <param name="Key">The key.</param>
/// <param name="Value">The value.</param>
public sealed record OtlpAttribute(string Key, OtlpValue Value);
