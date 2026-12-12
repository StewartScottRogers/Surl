namespace Surl.ObliviousHttp;

/// <summary>A Binary HTTP request (RFC 9292 section 3.1 and 3.2), as the gateway's inner request.</summary>
/// <param name="Method">The request method.</param>
/// <param name="Scheme">The request scheme.</param>
/// <param name="Authority">The authority, empty when the message names none.</param>
/// <param name="Path">The request target path and query.</param>
/// <param name="Fields">The header section, in order.</param>
/// <param name="Content">The content, empty when there is none.</param>
/// <param name="Trailers">The trailer section, in order.</param>
public sealed record BinaryHttpRequest(
    string Method,
    string Scheme,
    string Authority,
    string Path,
    IReadOnlyList<BinaryHttpField> Fields,
    ReadOnlyMemory<byte> Content,
    IReadOnlyList<BinaryHttpField> Trailers);
