using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads <c>--ws-subprotocol</c> and checks it and <c>--ws-subprotocol-required</c> against the rest of the line by ADR-0225 decision 3.
/// Every refusal is <see cref="SurlExitCode.FailedInit"/>, reads <c>option &lt;name&gt;: &lt;reason&gt;</c> and is a fixed text.
/// </summary>
internal static class WebSocketSubprotocolOptionReader
{
    /// <summary>The refusal of a name that is none of the subprotocols Surl speaks; it names all three and echoes nothing given.</summary>
    public const string UnknownName = "the name must be graphql-transport-ws, wamp.2.json or v12.stomp";

    /// <summary>The refusal of <c>--ws-subprotocol</c> with no <c>ws</c> or <c>wss</c> listen URL.</summary>
    public const string NeedsAWebSocketListenUrl = "option ws-subprotocol: needs a ws or wss listen URL";

    /// <summary>The refusal of <c>--ws-subprotocol-required</c> without <c>--ws-subprotocol</c>.</summary>
    public const string RequiredNeedsASubprotocol = "option ws-subprotocol-required: needs --ws-subprotocol";

    /// <summary>The subprotocol names the option accepts, as each is written in <c>Sec-WebSocket-Protocol</c>.</summary>
    public static readonly IReadOnlyList<string> Names = ["graphql-transport-ws", "wamp.2.json", "v12.stomp"];

    /// <summary><see cref="ReadName"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> Name = new(
        ReadName,
        new("name", "graphql-transport-ws, wamp.2.json or v12.stomp, exactly as written"));

    /// <summary>Reads the name of <c>--ws-subprotocol</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The name, when accepted; empty otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadName(string argument, out string value)
    {
        var accepted = Names.Contains(argument, StringComparer.Ordinal);
        value = accepted ? argument : string.Empty;

        return accepted ? null : UnknownName;
    }

    /// <summary>Refuses <c>--ws-subprotocol-required</c> without a subprotocol, then a subprotocol without a WebSocket listen URL.</summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <param name="listenUrls">Every listen URL the line serves.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls)
    {
        var reason = FindReason(commandLine, listenUrls);

        return reason is null ? null : new CommandLineFailure(SurlExitCode.FailedInit, reason, FollowedByTryHelpLine: true);
    }

    private static string? FindReason(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls)
    {
        if (commandLine.WsSubprotocols.Count == 0)
        {
            return commandLine.WsSubprotocolRequired ? RequiredNeedsASubprotocol : null;
        }

        return listenUrls.Any(listenUrl => listenUrl.Scheme is "ws" or "wss") ? null : NeedsAWebSocketListenUrl;
    }
}
