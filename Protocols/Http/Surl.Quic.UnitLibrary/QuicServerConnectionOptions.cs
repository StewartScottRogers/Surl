using System.Security.Cryptography;

namespace Surl.Quic;

/// <summary>
/// What a <see cref="QuicServerConnection"/> serves: the certificate, the ALPN protocols, the
/// timeouts and the flow-control credit its transport parameters grant. The defaults are ADR-0082
/// decision 4's for HTTP/3.
/// </summary>
public sealed class QuicServerConnectionOptions
{
    /// <summary>The certificate chain in DER, end-entity certificate first (ADR-0010 section 3).</summary>
    public required IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain { get; init; }

    /// <summary>The end-entity certificate's private key: RSA, or ECDSA on P-256, P-384 or P-521.</summary>
    public required AsymmetricAlgorithm CertificateKey { get; init; }

    /// <summary>The ALPN protocols agreed, in the server's order of preference; <c>h3</c> by default.</summary>
    public IReadOnlyList<string> ApplicationProtocols { get; init; } = ["h3"];

    /// <summary>
    /// The idle timeout, sent as <c>max_idle_timeout</c>; 30 seconds by default, and
    /// <see cref="TimeSpan.Zero"/> for none. The connection is discarded silently once no packet
    /// has gone either way for the smaller of this and the client's, or for three current probe
    /// timeouts where those are longer (RFC 9000 section 10.1).
    /// </summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the handshake may take from the client's first Initial, or null for no limit
    /// (ADR-0082 decision 7, <c>--head-timeout</c>). Past it the connection ends with
    /// <c>CONNECTION_CLOSE</c> <c>NO_ERROR</c>.
    /// </summary>
    public TimeSpan? HandshakeTimeout { get; init; }

    /// <summary><c>initial_max_data</c>: 1048576 by default.</summary>
    public ulong InitialMaxData { get; init; } = 1048576;

    /// <summary><c>initial_max_stream_data_bidi_remote</c>: 262144 by default.</summary>
    public ulong InitialMaxStreamDataBidiRemote { get; init; } = 262144;

    /// <summary><c>initial_max_stream_data_uni</c>: 65536 by default.</summary>
    public ulong InitialMaxStreamDataUni { get; init; } = 65536;

    /// <summary><c>initial_max_streams_bidi</c>: 100 by default.</summary>
    public ulong InitialMaxStreamsBidi { get; init; } = 100;

    /// <summary><c>initial_max_streams_uni</c>: 3 by default, HTTP/3's control and QPACK streams.</summary>
    public ulong InitialMaxStreamsUni { get; init; } = 3;

    /// <summary>
    /// <c>max_datagram_frame_size</c> (RFC 9221 section 3): the largest <c>DATAGRAM</c> frame the
    /// server takes, type and length included, or null - the default, and HTTP/3's (ADR-0082
    /// decision 4) - to send no such parameter. A <c>DATAGRAM</c> frame received when this is null
    /// or 0, or one larger than it, ends the connection with <c>PROTOCOL_VIOLATION</c>.
    /// </summary>
    public ulong? MaxDatagramFrameSize { get; init; }

    /// <summary>
    /// Whether the server sends the empty <c>reset_stream_at</c> transport parameter
    /// (draft-ietf-quic-reliable-stream-reset-09 section 3) and so takes the client's
    /// <c>RESET_STREAM_AT</c> frames; false by default, and HTTP/3's (ADR-0082 decision 4). When it
    /// is false a <c>RESET_STREAM_AT</c> received is a frame type the server does not know,
    /// <c>FRAME_ENCODING_ERROR</c>, and <see cref="QuicStream.ResetAt"/> sends a plain
    /// <c>RESET_STREAM</c>, as it does when the client did not send the parameter.
    /// </summary>
    public bool ResetStreamAt { get; init; }

    /// <summary>
    /// Decides whether a client's certificate chain (DER, end-entity certificate first) is trusted,
    /// as ADR-0010 section 5 does for <c>--cacert</c>; passed to the TLS handshake as
    /// <c>TlsServerHandshakeOptions.TrustsClientCertificateChain</c>. When set, the handshake sends a
    /// CertificateRequest and requires a client certificate this returns true for; without one the
    /// connection ends with the TLS alert as a <c>CRYPTO_ERROR</c>. Null - the default - asks for
    /// no client certificate.
    /// </summary>
    public Func<IReadOnlyList<ReadOnlyMemory<byte>>, bool>? TrustsClientCertificateChain { get; init; }


    /// <summary>
    /// The ECH configurations served, most preferred first, each with its private key (ADR-0240 decision 8); passed to the
    /// TLS handshake as <c>TlsServerHandshakeOptions.EchKeys</c>. Empty - the default - ignores a ClientHello's
    /// <c>encrypted_client_hello</c>.
    /// </summary>
    public IReadOnlyList<Surl.Tls13.EchServerKey> EchKeys { get; init; } = [];

    /// <summary>
    /// Where the connection reports each STREAM and DATAGRAM frame payload it receives or sends, as
    /// <see cref="Surl.Protocol.Abstractions.ExchangeBytesLayer.Decrypted"/> bytes (ADR-0169 decision 1). CRYPTO, ACK and
    /// other control frames and every secret are never reported. Discards them by default.
    /// </summary>
    public Surl.Protocol.Abstractions.IDecryptedBytesSink DecryptedBytes { get; init; } = Surl.Protocol.Abstractions.DiscardingDecryptedBytesSink.Instance;
}
