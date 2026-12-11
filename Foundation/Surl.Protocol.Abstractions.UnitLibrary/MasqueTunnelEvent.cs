namespace Surl.Protocol.Abstractions;

/// <summary>
/// A MASQUE tunnel changed state: a <c>CONNECT-UDP</c> or <c>CONNECT-IP</c> tunnel was opened, refused or closed
/// (ADR-0216 decision 2). The MASQUE server publishes it with the tunnel's counters at that moment. It holds no payload
/// byte, no login, no <c>Proxy-Authorization</c> value and no resolved address. The status a refused <c>CONNECT</c> was
/// answered with is in the exchange log, not here.
/// </summary>
/// <param name="ExchangeId">The exchange of the <c>CONNECT</c> request, when it has one.</param>
/// <param name="Kind">One of <see cref="ConnectUdp"/> or <see cref="ConnectIp"/>. The control endpoint and <c>surl-mcp</c> write it as <c>fault_kind</c> and <c>masque_kind</c>, because <c>kind</c> names the event.</param>
/// <param name="Target">The target host and port of a <c>connect-udp</c> tunnel, or the target and protocol of a <c>connect-ip</c> template.</param>
/// <param name="State">One of <see cref="Opened"/>, <see cref="Refused"/> or <see cref="Closed"/>.</param>
/// <param name="DatagramsFromClient">The datagrams received from the client so far.</param>
/// <param name="DatagramsToClient">The datagrams sent to the client so far.</param>
/// <param name="BytesFromClient">The tunnelled bytes received from the client so far.</param>
/// <param name="BytesToClient">The tunnelled bytes sent to the client so far.</param>
public sealed record MasqueTunnelEvent(
    long? ExchangeId,
    string Kind,
    string Target,
    string State,
    long DatagramsFromClient,
    long DatagramsToClient,
    long BytesFromClient,
    long BytesToClient) : SurlEvent
{
    /// <summary>The kind of a <c>CONNECT-UDP</c> tunnel.</summary>
    public const string ConnectUdp = "connect-udp";

    /// <summary>The kind of a <c>CONNECT-IP</c> tunnel.</summary>
    public const string ConnectIp = "connect-ip";

    /// <summary>The state of a tunnel opened after a <c>200</c>.</summary>
    public const string Opened = "opened";

    /// <summary>The state of a <c>CONNECT</c> answered <c>4xx</c> or <c>5xx</c>.</summary>
    public const string Refused = "refused";

    /// <summary>The state of a tunnel that ended by stream end, reset, idle timeout, <c>reset</c> or the instance stopping.</summary>
    public const string Closed = "closed";

    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme => "masque";

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Name(nameof(Kind), Kind);
        writer.Text(nameof(Target), Target);
        writer.Text(nameof(State), State);
        writer.Number(nameof(DatagramsFromClient), DatagramsFromClient);
        writer.Number(nameof(DatagramsToClient), DatagramsToClient);
        writer.Number(nameof(BytesFromClient), BytesFromClient);
        writer.Number(nameof(BytesToClient), BytesToClient);
    }
}
