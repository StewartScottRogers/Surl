namespace Surl.Protocol.Abstractions;

/// <summary>
/// Thrown by <see cref="IConnection.UpgradeToTlsAsync"/> when a TLS handshake fails: the
/// client's alert, a version outside the accepted range, a client certificate that fails
/// verification, or the peer closing (ADR-0010, section 1). The connection is unusable
/// afterwards. It is an <see cref="IOException"/>, like every other transport failure. Its
/// message may be read by a protocol server and is fixed, surl-authored text; why the
/// handshake failed is <see cref="OperatorReason"/>.
/// </summary>
public sealed class TlsHandshakeException : IOException
{
    /// <summary>
    /// Creates the exception for a handshake that failed with <paramref name="innerException"/>.
    /// </summary>
    /// <param name="message">What failed, in surl's own fixed words.</param>
    /// <param name="innerException">The exception behind the failure, or <see langword="null"/>.</param>
    /// <param name="operatorReason">
    /// Why it failed, for the operator's log; <see langword="null"/> when nothing more than
    /// <paramref name="message"/> is known.
    /// </param>
    public TlsHandshakeException(string message, Exception? innerException, string? operatorReason = null)
        : base(message, innerException) =>
        OperatorReason = operatorReason ?? message;

    /// <summary>
    /// Why the handshake failed, for the operator's log only, never for a byte sent to a peer
    /// (NFR-019, ADR-0207): it may hold platform error text and a TLS-SRP user name.
    /// </summary>
    public string OperatorReason { get; }
}
