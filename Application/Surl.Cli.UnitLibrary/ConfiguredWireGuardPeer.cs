using System.Net;

namespace Surl.Cli;

/// <summary>
/// One <c>--wireguard-peer</c> item (ADR-0219 decision 3): an allowed client of the WireGuard peer, by its public key.
/// </summary>
/// <param name="PublicKey">The client's public key as base64 of its 32 bytes, in the canonical spelling <c>wg pubkey</c> writes.</param>
/// <param name="ClientAddress">The inner address the client uses; <see langword="null"/> when every address is allowed.</param>
public sealed record ConfiguredWireGuardPeer(string PublicKey, IPAddress? ClientAddress);
