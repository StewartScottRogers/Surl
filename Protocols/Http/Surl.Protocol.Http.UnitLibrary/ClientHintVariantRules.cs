namespace Surl.Protocol.Http;

/// <summary>
/// The <c>--vary</c> rules one HTTP server holds (ADR-0226 decisions 7 and 8): which file a request is served from, and which
/// request fields a cache must key the answer on.
/// </summary>
public sealed class ClientHintVariantRules
{
    private readonly IReadOnlyList<ClientHintVariantRule> rules;

    /// <summary>Creates the rules.</summary>
    /// <param name="rules">The rules, in the order given; the first that fits chooses.</param>
    public ClientHintVariantRules(IReadOnlyList<ClientHintVariantRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        this.rules = rules;
    }

    /// <summary>Whether some rule's path pattern matches <paramref name="requestPath"/>.</summary>
    /// <param name="requestPath">The request path, without query or fragment.</param>
    /// <returns><see langword="true"/> when a rule reads a field for this path.</returns>
    public bool AnyMatches(string requestPath) => rules.Any(rule => ScriptedHttpResponses.MatchesPath(rule.PathPattern, requestPath));

    /// <summary>The field of every rule whose path pattern matches, once each (without case), in the order the rules were given.</summary>
    /// <param name="requestPath">The request path, without query or fragment.</param>
    /// <returns>The field names.</returns>
    public IReadOnlyList<string> FieldsFor(string requestPath) =>
        [.. rules
            .Where(rule => ScriptedHttpResponses.MatchesPath(rule.PathPattern, requestPath))
            .Select(rule => rule.Field)
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The first rule, in the order given, whose path matches and whose field is present with a matching value.</summary>
    /// <param name="requestPath">The request path, without query or fragment.</param>
    /// <param name="requestFields">The request's fields; lines of one field are joined with <c>, </c>.</param>
    /// <returns>The choice, <see cref="ClientHintChoice.None"/> when no rule fits.</returns>
    public ClientHintChoice Choose(string requestPath, IReadOnlyList<KeyValuePair<string, string>> requestFields)
    {
        ArgumentNullException.ThrowIfNull(requestFields);
        for (var index = 0; index < rules.Count; index++)
        {
            var rule = rules[index];
            if (ScriptedHttpResponses.MatchesPath(rule.PathPattern, requestPath)
                && ValueOf(requestFields, rule.Field) is { } value
                && ScriptedHttpResponses.MatchesPath(rule.ValuePattern, value))
            {
                return new ClientHintChoice(index + 1, rule.Field, value, rule.File);
            }
        }

        return ClientHintChoice.None;
    }

    private static string? ValueOf(IReadOnlyList<KeyValuePair<string, string>> fields, string name)
    {
        var values = fields.Where(field => field.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(field => field.Value.Trim()).ToArray();

        return values.Length == 0 ? null : string.Join(", ", values);
    }
}
