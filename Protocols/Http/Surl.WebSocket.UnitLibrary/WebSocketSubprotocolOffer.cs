using Surl.HttpMessage;

namespace Surl.WebSocket;

/// <summary>
/// The subprotocols a client's upgrade request offers in its <c>Sec-WebSocket-Protocol</c> fields
/// (RFC 6455 section 4.1; ADR-0225 decision 2).
/// </summary>
/// <param name="Names">Every non-empty element of every field, trimmed, in the client's order.</param>
/// <param name="IsWellFormed">Whether every element is an RFC 9110 token: none is empty and none holds a character a token may not.</param>
public sealed record WebSocketSubprotocolOffer(IReadOnlyList<string> Names, bool IsWellFormed)
{
    private const string TokenSymbols = "!#$%&'*+-.^_`|~";

    /// <summary>
    /// Reads the offer of <paramref name="head"/>; a request with no such field offers nothing and is well formed.
    /// </summary>
    /// <param name="head">The upgrade request's head.</param>
    /// <returns>The offer.</returns>
    public static WebSocketSubprotocolOffer Read(HttpRequestHead head)
    {
        ArgumentNullException.ThrowIfNull(head);

        var elements = head.GetFieldValues("Sec-WebSocket-Protocol")
            .SelectMany(value => value.Split(','))
            .Select(element => element.Trim(' ', '\t'))
            .ToList();

        return new WebSocketSubprotocolOffer(
            elements.Where(element => element.Length > 0).ToList(),
            elements.All(IsToken));
    }

    private static bool IsToken(string element) =>
        element.Length > 0 && element.All(character => char.IsAsciiLetterOrDigit(character) || TokenSymbols.Contains(character, StringComparison.Ordinal));
}
