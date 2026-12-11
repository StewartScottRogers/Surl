namespace Surl.Protocol.Http;

/// <summary>
/// One extra response field and the request paths whose answers it is added to (ADR-0209 decisions 2 and 3). The server writes
/// <see cref="Value"/> as given and never parses or checks it.
/// </summary>
/// <param name="PathPattern">
/// <c>*</c> alone for every path, or a pattern starting with <c>/</c> in which each <c>*</c> matches any run of characters,
/// <c>/</c> included; compared case-sensitively with the request path, without its query or fragment.
/// </param>
/// <param name="Name">The field name, as written on HTTP/1.x and lower-cased by the HTTP/2 and HTTP/3 writers.</param>
/// <param name="Value">The field value, one line.</param>
public sealed record ResponseHeaderDefinition(string PathPattern, string Name, string Value)
{
    /// <summary>Whether an answer to a request for <paramref name="target"/> carries this field.</summary>
    /// <param name="target">The request target: a path, with or without a query, or an absolute URL.</param>
    /// <returns><see langword="true"/> when <see cref="PathPattern"/> matches the target's path.</returns>
    public bool MatchesTarget(string target)
    {
        ArgumentNullException.ThrowIfNull(target);

        return ScriptedHttpResponses.MatchesPath(PathPattern, CookieHandler.PathOf(target));
    }
}
