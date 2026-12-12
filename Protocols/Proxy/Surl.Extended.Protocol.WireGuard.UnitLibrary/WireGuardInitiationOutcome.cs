namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// How the peer judged one datagram that might be a handshake initiation. Every outcome but <see cref="Answered"/> is silence
/// on the wire: the whitepaper has no error message to send (ADR-0219 decision 2).
/// </summary>
public enum WireGuardInitiationOutcome
{
    /// <summary>A valid initiation from an allowed peer; a handshake response was sent.</summary>
    Answered = 0,

    /// <summary>The datagram is not 148 bytes long.</summary>
    WrongLength,

    /// <summary>The datagram's type is not 1 (initiation), or one of its three reserved bytes is not zero.</summary>
    NotAnInitiation,

    /// <summary><c>mac1</c> is not the keyed hash of the message under this peer's public key.</summary>
    BadMac1,

    /// <summary>The initiation's encrypted static key or timestamp did not authenticate, or it carried a low-order key.</summary>
    NotAuthentic,

    /// <summary>The decrypted static key is not one of the allowed peers.</summary>
    UnknownPeer,

    /// <summary>A <c>refuse-login</c> fault rule refused the handshake.</summary>
    RefusedByFault,

    /// <summary>The timestamp is not newer than the last one the peer accepted from that client.</summary>
    ReplayedTimestamp,

    /// <summary>The peer is under load and the initiation had no right <c>mac2</c>: a type 3 cookie reply was sent, and the client retries with the cookie.</summary>
    CookieReplied,
}
