namespace Surl.Protocol.Abstractions;

/// <summary>
/// An Oblivious HTTP gateway answered the request sealed inside an encapsulated request (ADR-0215 decision 6; RFC 9458). The
/// gateway publishes it after the inner request is answered, so a test sees what the target received without seeing the client.
/// It holds the inner request's scheme, method, authority and path (without its query) and the inner answer's status, and no
/// field, body, key, nonce or ciphertext.
/// </summary>
/// <param name="ExchangeId">The exchange of the outer request, when it has one.</param>
/// <param name="Scheme">The scheme the outer request arrived on (<c>http</c> or <c>https</c>).</param>
/// <param name="InnerScheme">The scheme the inner request names; the gateway does not check it.</param>
/// <param name="Method">The inner request's method.</param>
/// <param name="Authority">The inner request's authority, empty when it names none; the gateway does not check it.</param>
/// <param name="Path">The inner request's path, without its query.</param>
/// <param name="Status">The status the inner request was answered with, inside the encapsulation.</param>
public sealed record ObliviousRequestEvent(
    long? ExchangeId,
    string Scheme,
    string InnerScheme,
    string Method,
    string Authority,
    string Path,
    int Status) : SurlEvent
{
    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme { get; } = Scheme;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(InnerScheme), InnerScheme);
        writer.Text(nameof(Method), Method);
        writer.Text(nameof(Authority), Authority);
        writer.Text(nameof(Path), Path);
        writer.Number(nameof(Status), Status);
    }
}
