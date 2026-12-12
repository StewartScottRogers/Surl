namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// Tells a streaming <c>subscription</c> operation from a single-result <c>query</c> or <c>mutation</c> (<c>PROTOCOL.md</c>,
/// "Streaming operation" and "Single result operation") by the keyword its document starts with.
/// </summary>
internal static class GraphqlOperationKind
{
    private const string SubscriptionKeyword = "subscription";

    /// <summary>
    /// Whether <paramref name="query"/> starts with the <c>subscription</c> keyword, after the whitespace, commas and comments
    /// GraphQL ignores. A shorthand <c>{ ... }</c>, <c>query</c> and <c>mutation</c> do not.
    /// </summary>
    /// <param name="query">The operation document.</param>
    /// <returns><see langword="true"/> for a streaming operation.</returns>
    public static bool IsSubscription(string query)
    {
        var start = IndexOfFirstToken(query);
        var end = start + SubscriptionKeyword.Length;

        return query.AsSpan(start).StartsWith(SubscriptionKeyword, StringComparison.Ordinal)
            && (end == query.Length || !IsNameCharacter(query[end]));
    }

    private static int IndexOfFirstToken(string query)
    {
        var index = 0;
        while (index < query.Length)
        {
            if (query[index] == '#')
            {
                index = IndexAfterComment(query, index);
            }
            else if (IsIgnored(query[index]))
            {
                index++;
            }
            else
            {
                break;
            }
        }

        return index;
    }

    private static int IndexAfterComment(string query, int commentStart)
    {
        var lineEnd = query.IndexOf('\n', commentStart);

        return lineEnd < 0 ? query.Length : lineEnd + 1;
    }

    private static bool IsIgnored(char character) => char.IsWhiteSpace(character) || character is ',' or '﻿';

    private static bool IsNameCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character == '_';
}
