using System.Text;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// Which <c>--vary</c> rule chose the file an HTTP or HTTPS <c>GET</c> or <c>HEAD</c> request was answered with, or that
/// none did, published once per request whose path any <c>--vary</c> pattern matches, before the reply (ADR-0226
/// decision 10).
/// </summary>
/// <param name="ExchangeId">The exchange whose request was judged.</param>
/// <param name="Scheme">The scheme the request arrived on (<c>http</c> or <c>https</c>).</param>
/// <param name="Path">The request path.</param>
/// <param name="RuleNumber">The 1-based position of the rule among the <c>--vary</c> items as given; <c>0</c> when none matched.</param>
/// <param name="Field">The request header field the rule reads; empty when <paramref name="RuleNumber"/> is <c>0</c>.</param>
/// <param name="Value">The request's value of that field, bounded to 256 bytes; empty when no rule matched or the field was absent.</param>
/// <param name="File">The content-store path the rule chose; empty when <paramref name="RuleNumber"/> is <c>0</c>.</param>
public sealed record ClientHintRuleAppliedEvent(
    long? ExchangeId,
    string Scheme,
    string Path,
    int RuleNumber,
    string Field,
    string Value,
    string File) : SurlEvent
{
    /// <summary>The most bytes of a field value an event holds.</summary>
    public const int MaxValueBytes = 256;

    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <inheritdoc />
    public override string? Scheme { get; } = Scheme;

    /// <summary>The request's value of the rule's field, cut to <see cref="MaxValueBytes"/> UTF-8 bytes.</summary>
    public string Value { get; } = Bound(Value);

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(Scheme), Scheme);
        writer.Text(nameof(Path), Path);
        writer.Number(nameof(RuleNumber), RuleNumber);
        writer.Text(nameof(Field), Field);
        writer.Text(nameof(Value), Value);
        writer.Text(nameof(File), File);
    }

    private static string Bound(string value)
    {
        if (Encoding.UTF8.GetByteCount(value) <= MaxValueBytes)
        {
            return value;
        }

        string cut = value;
        while (Encoding.UTF8.GetByteCount(cut) > MaxValueBytes)
        {
            cut = cut[..^1];
        }

        return char.IsHighSurrogate(cut[^1]) ? cut[..^1] : cut;
    }
}
