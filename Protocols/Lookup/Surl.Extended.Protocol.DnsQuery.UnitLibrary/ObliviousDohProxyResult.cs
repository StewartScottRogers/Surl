using Surl.HttpMessage;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>What an Oblivious DoH proxy answers its client: the target's answer unchanged, or a fixed refusal.</summary>
/// <param name="Status">The status to answer with: the target's, or <c>403</c>, <c>502</c> or <c>504</c>.</param>
/// <param name="ContentType">The <c>Content-Type</c> to answer with, or <see langword="null"/> when the target sent none.</param>
/// <param name="Body">The body to answer with.</param>
/// <param name="ProxyStatus">The <c>Proxy-Status</c> field value (RFC 9209): <c>surl; received-status=n</c> or <c>surl; error=type</c>.</param>
public sealed record ObliviousDohProxyResult(HttpStatus Status, string? ContentType, byte[] Body, string ProxyStatus);
