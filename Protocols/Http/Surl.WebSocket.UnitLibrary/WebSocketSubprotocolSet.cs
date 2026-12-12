namespace Surl.WebSocket;

/// <summary>
/// The subprotocols one WebSocket server speaks (ADR-0225 decision 1). Registering one is adding
/// it here; nothing switches on a name.
/// </summary>
public sealed class WebSocketSubprotocolSet
{
    private readonly Dictionary<string, IWebSocketSubprotocol> byName = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates a set of <paramref name="subprotocols"/>; when two share a name, the first is kept.
    /// </summary>
    /// <param name="subprotocols">The subprotocols served.</param>
    public WebSocketSubprotocolSet(IEnumerable<IWebSocketSubprotocol> subprotocols)
    {
        ArgumentNullException.ThrowIfNull(subprotocols);

        foreach (var subprotocol in subprotocols)
        {
            byName.TryAdd(subprotocol.Name, subprotocol);
        }
    }

    /// <summary>
    /// How many subprotocols are served.
    /// </summary>
    public int Count => byName.Count;

    /// <summary>
    /// Chooses the first name in the client's order that the set serves (RFC 6455 section 4.1: the
    /// client lists in preference order).
    /// </summary>
    /// <param name="offeredNames">The names the client offered, in its order.</param>
    /// <returns>The subprotocol to name in the <c>101</c>; <see langword="null"/> when none offered is served.</returns>
    public IWebSocketSubprotocol? Choose(IReadOnlyList<string> offeredNames)
    {
        ArgumentNullException.ThrowIfNull(offeredNames);

        return offeredNames.Select(name => byName.GetValueOrDefault(name)).FirstOrDefault(found => found is not null);
    }
}
