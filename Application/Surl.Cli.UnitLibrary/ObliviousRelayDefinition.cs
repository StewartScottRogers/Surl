namespace Surl.Cli;

/// <summary>
/// One <c>--ohttp-relay</c> argument (ADR-0215 decision 4, amendment 2): the path the relay answers at and the gateway it forwards to.
/// </summary>
/// <param name="RelayPath">The absolute path the relay resource answers at.</param>
/// <param name="GatewayIsSecure"><see langword="true"/> when the gateway URL is <c>https</c>.</param>
/// <param name="GatewayHost">The gateway's host, an IPv6 literal without brackets.</param>
/// <param name="GatewayPort">The gateway's port, 1 to 65535; the scheme's own when the URL gave none.</param>
/// <param name="GatewayPath">The absolute path the gateway resource answers at.</param>
public sealed record ObliviousRelayDefinition(string RelayPath, bool GatewayIsSecure, string GatewayHost, int GatewayPort, string GatewayPath);
