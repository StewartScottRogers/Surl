namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>What <see cref="ObliviousDohTarget.Open" /> found, in the order it judges (ADR-0222 decision 3).</summary>
public enum ObliviousDohOpenResult
{
    /// <summary>The query opened to a DNS message.</summary>
    Opened,

    /// <summary>The key id is not this target's (checked before decryption).</summary>
    UnknownKeyId,

    /// <summary>The message type is not 0x01.</summary>
    WrongMessageType,

    /// <summary>The bytes are no message, the encapsulated key is unusable, or the ciphertext did not authenticate.</summary>
    OpenFailed,

    /// <summary>The padding holds a byte that is not zero (RFC 9230 section 6.1).</summary>
    BadPadding,

    /// <summary>The plaintext's fields are cut short or empty, or its DNS message cannot be read.</summary>
    MalformedDnsMessage,
}
