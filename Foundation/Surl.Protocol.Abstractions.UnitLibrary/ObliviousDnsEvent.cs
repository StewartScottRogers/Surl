namespace Surl.Protocol.Abstractions;

/// <summary>
/// An Oblivious DNS over HTTPS query was answered or refused (ADR-0222 decision 5; RFC 9230). The target publishes it after
/// sealing: the question it opened and what it answered. The proxy publishes it after relaying: the target it relayed to and the
/// status it relayed, never a name, since a proxy cannot read the query. It holds no key, nonce, ciphertext or client address.
/// </summary>
/// <param name="ExchangeId">The exchange of the outer request, when it has one.</param>
/// <param name="Role">One of <see cref="Target"/> or <see cref="Proxy"/>.</param>
/// <param name="Name">The question's name a target opened, or <see langword="null"/> when the query did not open or the role is the proxy.</param>
/// <param name="RecordType">The question's type a target opened (<c>A</c>, <c>MX</c>, <c>TYPE65280</c>), or <see langword="null"/>.</param>
/// <param name="ResponseCode">The response code a target answered (<c>NOERROR</c>, <c>NXDOMAIN</c>), or <see langword="null"/>.</param>
/// <param name="TargetHost">The host a proxy relayed to, or <see langword="null"/>.</param>
/// <param name="TargetPath">The path a proxy relayed to, or <see langword="null"/>.</param>
/// <param name="Status">The HTTP status the outer exchange was answered with.</param>
public sealed record ObliviousDnsEvent(
    long? ExchangeId,
    string Role,
    string? Name,
    string? RecordType,
    string? ResponseCode,
    string? TargetHost,
    string? TargetPath,
    int Status) : SurlEvent
{
    /// <summary>The role of an Oblivious DoH target.</summary>
    public const string Target = "target";

    /// <summary>The role of an Oblivious DoH proxy.</summary>
    public const string Proxy = "proxy";

    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme => "dns";

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Name(nameof(Role), Role);
        writer.Text(nameof(Name), Name);
        writer.Text(nameof(RecordType), RecordType);
        writer.Text(nameof(ResponseCode), ResponseCode);
        writer.Text(nameof(TargetHost), TargetHost);
        writer.Text(nameof(TargetPath), TargetPath);
        writer.Number(nameof(Status), Status);
    }
}
