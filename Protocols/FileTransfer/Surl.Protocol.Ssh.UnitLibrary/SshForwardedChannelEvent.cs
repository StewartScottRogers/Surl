using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ssh;

/// <summary>
/// A <c>direct-tcpip</c> channel (RFC 4254, section 7.2) opened, closed or refused (ADR-0051
/// Amendment 3 decision 6): scheme <c>ssh</c>, command <c>direct-tcpip</c>, the destination the
/// client named, and, once closed, the bytes each way.
/// </summary>
/// <param name="ExchangeId">The exchange the channel belongs to.</param>
/// <param name="Account">The account logged in, or <see langword="null"/> for an unchecked login.</param>
/// <param name="Target">The destination the client named, <c>&lt;host&gt;:&lt;port&gt;</c>.</param>
/// <param name="Phase">Whether the channel was opened, closed or refused.</param>
public sealed record SshForwardedChannelEvent(long? ExchangeId, string? Account, string Target, SshForwardedChannelPhase Phase) : SurlEvent
{
    /// <summary>
    /// The command every one of these events names.
    /// </summary>
    public const string CommandName = "direct-tcpip";

    /// <inheritdoc/>
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc/>
    public override string? Account { get; } = Account;

    /// <inheritdoc/>
    public override string? Scheme => "ssh";

    /// <summary>
    /// The command, always <see cref="CommandName"/>.
    /// </summary>
    public string Command => CommandName;

    /// <summary>
    /// The originator address and port the client gave, <c>&lt;address&gt;:&lt;port&gt;</c>, as text.
    /// </summary>
    public string Originator { get; init; } = string.Empty;

    /// <summary>
    /// The <c>CHANNEL_OPEN_FAILURE</c> reason code, when <see cref="Phase"/> is <see cref="SshForwardedChannelPhase.Refused"/>.
    /// </summary>
    public uint? ReasonCode { get; init; }

    /// <summary>
    /// The bytes the client sent to the destination, once closed.
    /// </summary>
    public long BytesToOrigin { get; init; }

    /// <summary>
    /// The bytes the destination sent to the client, once closed.
    /// </summary>
    public long BytesFromOrigin { get; init; }

    /// <summary>
    /// Which side ended the channel, once closed.
    /// </summary>
    public SshForwardedChannelEnd? ClosedBy { get; init; }

    /// <inheritdoc/>
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(Account), Account);
        writer.Text(nameof(Command), Command);
        writer.Text(nameof(Target), Target);
        writer.Text(nameof(Originator), Originator);
        writer.Choice(nameof(Phase), Phase);
        writer.Number(nameof(ReasonCode), ReasonCode);
        writer.Number(nameof(BytesToOrigin), BytesToOrigin);
        writer.Number(nameof(BytesFromOrigin), BytesFromOrigin);
        if (ClosedBy is { } closedBy)
        {
            writer.Choice(nameof(ClosedBy), closedBy);
        }
    }
}
