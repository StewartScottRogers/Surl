namespace Surl.Protocol.Abstractions;

/// <summary>
/// What an <see cref="ITlsStreamUpgrader"/> hands back once the server TLS handshake over a transport stream has completed
/// (ADR-0219 decision 5).
/// </summary>
/// <param name="SecuredStream">The stream that carries plaintext in and out and the TLS records over the transport; the caller disposes it before the transport.</param>
/// <param name="Session">What the handshake negotiated, for <see cref="IConnection.TlsSession"/>.</param>
/// <param name="SendCloseNotifyAsync">Sends the TLS close_notify alert on <paramref name="SecuredStream"/>; the caller calls it at most once, before it half-closes the transport.</param>
public sealed record TlsUpgradeResult(Stream SecuredStream, TlsSession Session, Func<CancellationToken, Task> SendCloseNotifyAsync);
