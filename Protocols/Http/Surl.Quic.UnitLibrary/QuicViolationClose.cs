using Surl.Tls13;

namespace Surl.Quic;

/// <summary>
/// The server's own <c>CONNECTION_CLOSE</c> because the client broke a rule of QUIC or TLS. Only
/// <see cref="ErrorCode"/> is sent; <see cref="Violation"/>'s text, which names the rule, is for
/// the operator's log.
/// </summary>
/// <param name="ErrorCode">The transport error code the <c>CONNECTION_CLOSE</c> carries (RFC 9000 section 20.1).</param>
/// <param name="Alert">The TLS alert when a TLS rule was broken, carried in <paramref name="ErrorCode"/> (RFC 9001 section 4.8); null for a QUIC rule.</param>
/// <param name="Violation">The <see cref="QuicTransportException"/> or <see cref="TlsAlertException"/> naming the rule.</param>
public sealed record QuicViolationClose(ulong ErrorCode, TlsAlert? Alert, Exception Violation);
