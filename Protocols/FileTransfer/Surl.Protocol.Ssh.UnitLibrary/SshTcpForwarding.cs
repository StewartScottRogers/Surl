using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ssh;

/// <summary>
/// What lets a logged-in client open <c>direct-tcpip</c> channels (RFC 4254, section 7.2; ADR-0051
/// Amendment 3): the destinations it may name and the seam the connection to one is opened through,
/// so the SSH library constructs no socket.
/// </summary>
/// <param name="Rule">Which destinations the channel request may name.</param>
/// <param name="Connector">Opens the connection to a destination the rule admits.</param>
public sealed record SshTcpForwarding(SshForwardingRule Rule, IOriginConnector Connector);
