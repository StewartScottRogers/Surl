namespace Surl.Otlp;

/// <summary>What the receiver answers one export with, for the HTTP server to write.</summary>
/// <param name="StatusCode">200, 400, 413 or 415.</param>
/// <param name="ContentType">The media type of the body; <see langword="null" /> for a 415, which has no encoding to answer in.</param>
/// <param name="Body">The body: the empty response, or a <c>google.rpc.Status</c>; empty for a 415.</param>
public sealed record OtlpReply(int StatusCode, string? ContentType, byte[] Body);
