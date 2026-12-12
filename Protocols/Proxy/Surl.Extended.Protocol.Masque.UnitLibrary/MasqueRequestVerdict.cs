using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>What <see cref="MasqueRequestJudge"/> decided about one request.</summary>
/// <param name="Refusal">The answer's fields when the request is refused; <see langword="null"/> when a tunnel may be opened.</param>
/// <param name="Path">The classified path; for a refusal before the path was read, the one that names no target.</param>
/// <param name="AccountName">The account that logged in, which a fault rule may be scoped to; <see langword="null"/> when none did.</param>
internal sealed record MasqueRequestVerdict(QpackFieldLine[]? Refusal, MasquePathClass Path, string? AccountName = null);
