namespace Surl.Protocol.Abstractions;

/// <summary>
/// A Privacy Pass issuer or origin answered a request (ADR-0224 decision 6 item 2; RFC 9576 to RFC 9578). It holds the exchange, what was
/// done, the request path and the public key ID of the key concerned, and why when something was refused. It holds no nonce, blinded
/// message, signature, token or private key: a spent nonce becomes visible only through the <c>privacy_pass</c> store's <c>list_spent</c>.
/// </summary>
/// <param name="ExchangeId">The exchange of the request, when it has one.</param>
/// <param name="Action">What was done.</param>
/// <param name="Path">The request path, without its query.</param>
/// <param name="KeyId">The token key's ID, as 64 upper-case hexadecimal digits (it is public).</param>
/// <param name="Reason">The refusal's name, or empty when nothing was refused (see <see cref="PrivacyPassAction"/>).</param>
public sealed record PrivacyPassEvent(
    long? ExchangeId,
    PrivacyPassAction Action,
    string Path,
    string KeyId,
    string Reason) : SurlEvent
{
    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Choice(nameof(Action), Action);
        writer.Text(nameof(Path), Path);
        writer.Text(nameof(KeyId), KeyId);
        writer.Text(nameof(Reason), Reason);
    }
}
