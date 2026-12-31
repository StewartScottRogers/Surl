namespace Surl.Tls13;

/// <summary>One ECHConfigExtension (RFC 9849 section 4.2): its type and its data.</summary>
/// <param name="Type">The extension type.</param>
/// <param name="Data">The extension data, without its two-byte length.</param>
public sealed record EchConfigExtension(ushort Type, ReadOnlyMemory<byte> Data);
