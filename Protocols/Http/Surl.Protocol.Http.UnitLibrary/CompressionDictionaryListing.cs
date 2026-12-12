namespace Surl.Protocol.Http;

/// <summary>A dictionary rule with what its file is now (ADR-0214 decision 8): the hash and size the store holds at this moment.</summary>
/// <param name="Rule">The rule.</param>
/// <param name="Sha256Hex">The lower-case hexadecimal SHA-256 of the file now; <see langword="null"/> when the file is missing or past the 1 MiB limit.</param>
/// <param name="Size">The file's size in bytes now; <see langword="null"/> when the file is missing.</param>
/// <param name="KeepOnReset">Whether a reset keeps the rule.</param>
public sealed record CompressionDictionaryListing(CompressionDictionaryRule Rule, string? Sha256Hex, long? Size, bool KeepOnReset);
