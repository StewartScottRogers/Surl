using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// What a protocol server learns about a completed TLS handshake on its connection
/// (ADR-0010, section 1), read from <see cref="IConnection.TlsSession"/>.
/// </summary>
/// <param name="Protocol">The negotiated version: <see cref="SslProtocols.Tls12"/> or <see cref="SslProtocols.Tls13"/> by default.</param>
/// <param name="CipherSuite">The negotiated cipher suite, for the verbose log.</param>
/// <param name="ApplicationProtocol">
/// The ALPN protocol ID agreed, as its ASCII string (<c>http/1.1</c>), or <see langword="null"/>
/// when the client offered none or none was agreed.
/// </param>
/// <param name="ServerName">
/// The SNI host name of the ClientHello the handshake ran on - the inner one when an ECH offer was
/// accepted - or <see langword="null"/>.
/// </param>
/// <param name="ClientCertificate">
/// The client's certificate when client verification is on and it passed; otherwise
/// <see langword="null"/>.
/// </param>
public sealed record TlsSession(
    SslProtocols Protocol,
    TlsCipherSuite CipherSuite,
    string? ApplicationProtocol,
    string? ServerName,
    X509Certificate2? ClientCertificate)
{
    /// <summary>
    /// The SRP user the client proved its password for, on a TLS-SRP session (ADR-0122 decision 5);
    /// <see langword="null"/> on any other session.
    /// </summary>
    public string? SrpUserName { get; init; }

    /// <summary>
    /// What became of the client's ECH offer (ADR-0240, decision 9). Set for TCP, Unix domain socket
    /// and QUIC handshakes; it stays <see cref="TlsEchOutcome.NotOffered"/>, whatever the client sent, on
    /// DTLS and TLS-SRP sessions and on a TCP ClientHello split over several TLS records.
    /// </summary>
    public TlsEchOutcome EchOutcome { get; init; }

    /// <summary>
    /// The outer ClientHello's SNI host name when <see cref="EchOutcome"/> is
    /// <see cref="TlsEchOutcome.Accepted"/>; otherwise <see langword="null"/> (a rejected offer's outer
    /// name is <see cref="ServerName"/>). Also <see langword="null"/> when the outer hello named none.
    /// </summary>
    public string? EchOuterServerName { get; init; }
}
