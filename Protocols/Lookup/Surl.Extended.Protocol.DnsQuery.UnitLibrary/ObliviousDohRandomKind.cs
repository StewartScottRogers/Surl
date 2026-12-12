namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>What an <see cref="IObliviousDohRandom" /> draw is for; a seeded source keeps one stream per kind (ADR-0222 decision 7).</summary>
public enum ObliviousDohRandomKind
{
    /// <summary>An X25519 private key.</summary>
    Key,

    /// <summary>An RFC 9230 <c>resp_nonce</c>.</summary>
    ResponseNonce,
}
