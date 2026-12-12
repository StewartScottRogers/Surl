namespace Surl.ObliviousHttp;

/// <summary>A Binary HTTP response (RFC 9292 section 3.1 and 3.2); no reason phrase is carried.</summary>
/// <param name="InformationalResponses">The 1xx responses that come first, in order.</param>
/// <param name="Status">The final status code, 200 to 599.</param>
/// <param name="Fields">The header section, in order.</param>
/// <param name="Content">The content, empty when there is none.</param>
/// <param name="Trailers">The trailer section, in order.</param>
public sealed record BinaryHttpResponse(
    IReadOnlyList<BinaryHttpInformationalResponse> InformationalResponses,
    int Status,
    IReadOnlyList<BinaryHttpField> Fields,
    ReadOnlyMemory<byte> Content,
    IReadOnlyList<BinaryHttpField> Trailers);
