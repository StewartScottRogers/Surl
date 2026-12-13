namespace Surl.Protocol.Http;

/// <summary>
/// The <c>Accept-CH</c> and <c>Critical-CH</c> advertisements one HTTP server makes (ADR-0226 decisions 3 to 5): for a request
/// path, the hints of every matching item, merged into one list with no duplicate (compared without case, the first spelling kept).
/// </summary>
public sealed class ClientHintHeaderRules
{
    private readonly IReadOnlyList<ClientHintHeaderRule> acceptRules;
    private readonly IReadOnlyList<ClientHintHeaderRule> criticalRules;

    /// <summary>Creates the advertisements.</summary>
    /// <param name="acceptRules">The <c>--accept-ch</c> items, in the order given.</param>
    /// <param name="criticalRules">The <c>--critical-ch</c> items, in the order given.</param>
    public ClientHintHeaderRules(IReadOnlyList<ClientHintHeaderRule> acceptRules, IReadOnlyList<ClientHintHeaderRule> criticalRules)
    {
        ArgumentNullException.ThrowIfNull(acceptRules);
        ArgumentNullException.ThrowIfNull(criticalRules);
        this.acceptRules = acceptRules;
        this.criticalRules = criticalRules;
    }

    /// <summary>The hints <c>Accept-CH</c> names on the answers to <paramref name="requestPath"/>.</summary>
    /// <param name="requestPath">The request path, without query or fragment.</param>
    /// <returns>The hints, empty when no item's pattern matches.</returns>
    public IReadOnlyList<string> AcceptHintsFor(string requestPath) => MergedHints(acceptRules, requestPath);

    /// <summary>The hints <c>Critical-CH</c> names on the answers to <paramref name="requestPath"/>.</summary>
    /// <param name="requestPath">The request path, without query or fragment.</param>
    /// <returns>The hints, empty when no item's pattern matches.</returns>
    public IReadOnlyList<string> CriticalHintsFor(string requestPath) => MergedHints(criticalRules, requestPath);

    private static string[] MergedHints(IReadOnlyList<ClientHintHeaderRule> rules, string requestPath) =>
        [.. rules
            .Where(rule => ScriptedHttpResponses.MatchesPath(rule.PathPattern, requestPath))
            .SelectMany(rule => rule.Hints)
            .Distinct(StringComparer.OrdinalIgnoreCase)];
}
