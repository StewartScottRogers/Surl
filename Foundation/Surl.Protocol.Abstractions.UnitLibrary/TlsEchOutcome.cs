namespace Surl.Protocol.Abstractions;

/// <summary>
/// What became of a client's Encrypted Client Hello offer (RFC 9849; ADR-0240, decision 9), as
/// <see cref="TlsSession.EchOutcome"/> reports it.
/// </summary>
public enum TlsEchOutcome
{
    /// <summary>The server saw no ECH offer.</summary>
    NotOffered = 0,

    /// <summary>The offer opened with one of the server's keys: the handshake ran on the inner ClientHello.</summary>
    Accepted = 1,

    /// <summary>
    /// The client offered ECH and the handshake ran on the outer ClientHello: no key opened the offer,
    /// or none was tried. GREASE is this too, since a server cannot tell it from an offer.
    /// </summary>
    Rejected = 2,
}
