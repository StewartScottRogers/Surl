namespace Surl.Api;

/// <summary>
/// Spells <see cref="SurlServerOptions.WebSocketEcho"/>, <see cref="SurlServerOptions.WebSocketSubprotocols"/> and
/// <see cref="SurlServerOptions.RequireWebSocketSubprotocol"/> as <c>--ws-echo</c>, <c>--ws-subprotocol</c> and
/// <c>--ws-subprotocol-required</c> (ADR-0225 decision 6, BL-2769).
/// </summary>
internal static class WebSocketArguments
{
    /// <summary>Appends the WebSocket options, in the order echo, one subprotocol each, required.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        if (options.WebSocketEcho)
        {
            arguments.Add("--ws-echo");
        }

        foreach (var subprotocol in options.WebSocketSubprotocols)
        {
            arguments.AddRange(["--ws-subprotocol", subprotocol]);
        }

        if (options.RequireWebSocketSubprotocol)
        {
            arguments.Add("--ws-subprotocol-required");
        }

        foreach (var version in options.WebSocketExtendedConnect)
        {
            arguments.AddRange(["--ws-extended-connect", version]);
        }
    }
}
