using System.Net;

namespace Surl.Core;

/// <summary>
/// A PROXY protocol header a connection began with (ADR-0239). What it claims is whatever the peer
/// said: a label, never proof of where the connection comes from.
/// </summary>
/// <param name="Version">The protocol version the header is written in, 1 or 2.</param>
/// <param name="Source">
/// The client the header claims, or <see langword="null"/> when it claims none (<c>UNKNOWN</c>,
/// <c>LOCAL</c>, or a family other than TCP over IPv4 or IPv6), so the connection keeps its own.
/// </param>
/// <param name="Destination">The address the client is claimed to have connected to; null exactly when <paramref name="Source"/> is.</param>
public sealed record ProxyProtocolHeader(int Version, IPEndPoint? Source, IPEndPoint? Destination);
