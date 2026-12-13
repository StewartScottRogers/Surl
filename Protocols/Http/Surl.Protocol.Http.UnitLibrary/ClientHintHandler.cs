using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Adds <c>Accept-CH</c> and <c>Critical-CH</c> to every answer for a path an item's pattern matches, one merged line each, and
/// <c>Vary</c> to the <c>200</c>, <c>206</c> and <c>304</c> answers to a <c>GET</c> or <c>HEAD</c>, naming the field of every
/// <c>--vary</c> rule whose path matches and each critical hint, merged into an existing <c>Vary</c> and leaving <c>Vary: *</c>
/// alone (RFC 8942 sections 2.2 and 3.1; RFC 9110 section 12.5.5; ADR-0226 decisions 5 and 8). Which file a rule chooses is the
/// answerer's. An answer no rule or item touches is returned as it is.
/// </summary>
/// <param name="handler">The handler whose answers gain the fields.</param>
/// <param name="headerRules">The advertisements.</param>
/// <param name="variantRules">The <c>--vary</c> rules.</param>
internal sealed class ClientHintHandler(IHttpRequestHandler handler, ClientHintHeaderRules headerRules, ClientHintVariantRules variantRules) : IHttpRequestHandler
{
    /// <summary>
    /// The handler wrapped in a <see cref="ClientHintHandler"/>, or <paramref name="handler"/> itself when neither kind of rule is given.
    /// </summary>
    /// <param name="handler">The handler whose answers gain the fields.</param>
    /// <param name="headerRules">The advertisements; null for none.</param>
    /// <param name="variantRules">The <c>--vary</c> rules; null for none.</param>
    /// <returns>The handler to serve with.</returns>
    public static IHttpRequestHandler Wrap(IHttpRequestHandler handler, ClientHintHeaderRules? headerRules, ClientHintVariantRules? variantRules) =>
        headerRules is null && variantRules is null
            ? handler
            : new ClientHintHandler(handler, headerRules ?? new ClientHintHeaderRules([], []), variantRules ?? new ClientHintVariantRules([]));

    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var answer = await handler.AnswerAsync(request, cancellationToken);
        var path = CookieHandler.PathOf(request.Target);
        var accept = headerRules.AcceptHintsFor(path);
        var critical = headerRules.CriticalHintsFor(path);
        var fields = answer.Fields.ToList();
        AddList(fields, "Accept-CH", accept);
        AddList(fields, "Critical-CH", critical);
        if (request.Method is "GET" or "HEAD" && answer.Status.Code is 200 or 206 or 304)
        {
            MergeVary(fields, [.. variantRules.FieldsFor(path).Concat(critical).Distinct(StringComparer.OrdinalIgnoreCase)]);
        }

        return answer with { Fields = fields };
    }

    private static void AddList(List<KeyValuePair<string, string>> fields, string name, IReadOnlyList<string> hints)
    {
        if (hints.Count > 0)
        {
            fields.Add(new(name, string.Join(", ", hints)));
        }
    }

    // The tokens missing from Vary are appended to the first Vary line; Vary: * stays (RFC 9110 section 12.5.5).
    private static void MergeVary(List<KeyValuePair<string, string>> fields, string[] wanted)
    {
        if (wanted.Length == 0)
        {
            return;
        }

        var varyIndexes = Enumerable.Range(0, fields.Count).Where(index => fields[index].Key.Equals("Vary", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (varyIndexes.Length == 0)
        {
            fields.Add(new("Vary", string.Join(", ", wanted)));

            return;
        }

        var held = varyIndexes.SelectMany(index => fields[index].Value.Split(',')).Select(token => token.Trim()).ToArray();
        var missing = wanted.Where(token => !held.Contains(token, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (!held.Contains("*") && missing.Length > 0)
        {
            fields[varyIndexes[0]] = new(fields[varyIndexes[0]].Key, fields[varyIndexes[0]].Value + ", " + string.Join(", ", missing));
        }
    }
}
