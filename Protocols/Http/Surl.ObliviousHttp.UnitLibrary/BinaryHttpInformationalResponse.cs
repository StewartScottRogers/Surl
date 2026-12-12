namespace Surl.ObliviousHttp;

/// <summary>An informational (1xx) response that precedes the final one (RFC 9292 section 3.5.1).</summary>
/// <param name="Status">The status code, 100 to 199.</param>
/// <param name="Fields">The header section, in order.</param>
public sealed record BinaryHttpInformationalResponse(int Status, IReadOnlyList<BinaryHttpField> Fields);
