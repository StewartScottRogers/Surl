namespace Surl.ObliviousHttp;

/// <summary>One field line of a header or trailer section (RFC 9292 section 3.6).</summary>
/// <param name="Name">The field name, one character per byte, lower case.</param>
/// <param name="Value">The field value, one character per byte.</param>
public sealed record BinaryHttpField(string Name, string Value);
