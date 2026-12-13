namespace Surl.Protocol.Abstractions;

/// <summary>
/// A WebSocket was opened, on HTTP/1.1, HTTP/2 or HTTP/3 (ADR-0227 decision 4; BL-2880). A test reads <see cref="HttpVersion"/> to
/// see which HTTP version the upgrade or extended CONNECT arrived on, with no branching on the scheme.
/// </summary>
/// <param name="ExchangeId">The exchange of the open, when it has one.</param>
/// <param name="Scheme">The scheme the open arrived on (<c>ws</c> or <c>wss</c>).</param>
/// <param name="Account">The connection's account name from the open's login, or <see langword="null"/>.</param>
/// <param name="HttpVersion">The HTTP version the WebSocket was opened on: <c>1.1</c>, <c>2</c> or <c>3</c>.</param>
/// <param name="Path">The request path the WebSocket was opened on.</param>
/// <param name="Subprotocol">The subprotocol chosen, or empty when none was.</param>
public sealed record WebSocketOpenedEvent(
    long? ExchangeId,
    string Scheme,
    string? Account,
    string HttpVersion,
    string Path,
    string Subprotocol) : SurlEvent
{
    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme { get; } = Scheme;

    /// <inheritdoc />
    public override string? Account { get; } = Account;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(Account), Account);
        writer.Text(nameof(HttpVersion), HttpVersion);
        writer.Text(nameof(Path), Path);
        writer.Text(nameof(Subprotocol), Subprotocol);
    }
}
