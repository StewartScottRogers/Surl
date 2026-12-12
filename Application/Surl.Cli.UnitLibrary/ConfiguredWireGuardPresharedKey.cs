namespace Surl.Cli;

/// <summary>
/// One <c>--wireguard-preshared-key</c> item (ADR-0219 decision 3): the file holding the preshared key of a listed client.
/// The file is read at start, never while parsing, and its content is never echoed.
/// </summary>
/// <param name="PublicKey">The client's public key as base64 of its 32 bytes, in the canonical spelling.</param>
/// <param name="File">The local file holding the preshared key, as written on the command line.</param>
public sealed record ConfiguredWireGuardPresharedKey(string PublicKey, string File);
