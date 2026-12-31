using System.Net;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// An accepted connection was closed unanswered, before any exchange began: by a listener whose peer is not one it
/// admits (ADR-0218, decision 6 - today a virtual machine socket listener whose endpoint names one VM and whose peer
/// is another, or whose peer cannot be read), or by the serving engine for a PROXY protocol header it refuses
/// (ADR-0239). It is the count of such refusals on the event stream; a connection past a connection limit is noted
/// in the log by the serving engine instead. It holds no bytes.
/// </summary>
/// <param name="ListenUrl">The listen URL that accepted the connection, as the instance reports it, bound port included.</param>
/// <param name="Scheme">The listen URL's scheme.</param>
/// <param name="Client">The peer's endpoint, or <see langword="null"/> when it could not be read.</param>
/// <param name="Reason"><see cref="WrongVirtualMachine"/>, <see cref="PeerUnreadable"/>, or <c>proxy-header-missing</c>, <c>proxy-header-malformed</c> or <c>proxy-header-timeout</c>.</param>
public sealed record PeerRefusedEvent(string ListenUrl, string Scheme, EndPoint? Client, string Reason) : SurlEvent
{
    /// <summary>The listener names one virtual machine and the peer is another.</summary>
    public const string WrongVirtualMachine = "wrong-virtual-machine";

    /// <summary>The peer's address could not be read, so it cannot be shown to be the named virtual machine.</summary>
    public const string PeerUnreadable = "peer-unreadable";

    /// <inheritdoc />
    public override string? Scheme { get; } = Scheme;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Text(nameof(ListenUrl), ListenUrl);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(Client), Client?.ToString());
        writer.Text(nameof(Reason), Reason);
    }
}
