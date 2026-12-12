namespace Surl.Otlp;

/// <summary>What the receiver knows of one accepted export besides its records.</summary>
/// <param name="Path">The request path, with the receiver's prefix.</param>
/// <param name="Encoding">The encoding the request used.</param>
/// <param name="ByteCount">The size of the decoded request body, after any gzip.</param>
public sealed record OtlpExport(string Path, OtlpEncoding Encoding, int ByteCount);
