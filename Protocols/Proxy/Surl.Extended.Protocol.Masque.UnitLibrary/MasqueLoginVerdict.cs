using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>What <see cref="MasqueProxyAuthentication"/> decided about one request's login.</summary>
/// <param name="Refusal">The refusal's fields; <see langword="null"/> when the request proceeds.</param>
/// <param name="AccountName">The account that logged in; <see langword="null"/> when none did (anonymous or refused).</param>
internal sealed record MasqueLoginVerdict(QpackFieldLine[]? Refusal, string? AccountName);
