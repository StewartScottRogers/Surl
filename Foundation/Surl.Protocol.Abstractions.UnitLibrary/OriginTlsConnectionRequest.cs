namespace Surl.Protocol.Abstractions;

/// <summary>
/// One <see cref="IOriginTlsConnector.ConnectAsync"/> call recorded by <see cref="InMemoryOriginTlsConnector"/>.
/// </summary>
/// <param name="Host">The host the server named.</param>
/// <param name="Port">The port the server named.</param>
/// <param name="ServerName">The name the server asked to handshake and verify for.</param>
/// <param name="VerifyCertificate">Whether the server asked for the certificate to be verified.</param>
/// <param name="Timeout">The timeout the server gave.</param>
public sealed record OriginTlsConnectionRequest(string Host, int Port, string ServerName, bool VerifyCertificate, TimeSpan Timeout);
