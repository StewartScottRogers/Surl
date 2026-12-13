using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads <c>--ws-extended-connect</c> and checks it against the listen URLs by ADR-0227 decision 3. Every refusal is
/// <see cref="SurlExitCode.FailedInit"/>, reads <c>option &lt;name&gt;: &lt;reason&gt;</c> and is a fixed text.
/// </summary>
internal static class WebSocketExtendedConnectOptionReader
{
    /// <summary>The value that opens a WebSocket by HTTP/2 extended CONNECT (RFC 8441).</summary>
    public const string Http2 = "h2";

    /// <summary>The value that opens a WebSocket by HTTP/3 extended CONNECT (RFC 9220).</summary>
    public const string Http3 = "h3";

    /// <summary>The refusal of a value that is neither <c>h2</c> nor <c>h3</c>; it names both and echoes nothing given.</summary>
    public const string UnknownVersion = "the version must be h2 or h3";

    /// <summary>The refusal of <c>--ws-extended-connect</c> with no <c>ws</c> or <c>wss</c> listen URL.</summary>
    public const string NeedsAWebSocketListenUrl = "option ws-extended-connect: needs a ws or wss listen URL";

    /// <summary>The refusal of <c>--ws-extended-connect h3</c> with no <c>https</c> listen URL.</summary>
    public const string Http3NeedsAnHttpsListenUrl = "option ws-extended-connect: h3 needs an https listen URL";

    /// <summary>The refusal of <c>--ws-extended-connect h3</c> without <c>--http3</c>.</summary>
    public const string Http3NeedsHttp3 = "option ws-extended-connect: h3 needs --http3";

    /// <summary>The values the option accepts, exactly as written.</summary>
    public static readonly IReadOnlyList<string> Versions = [Http2, Http3];

    /// <summary><see cref="ReadVersion"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> Version = new(
        ReadVersion,
        new("version", "h2 or h3, exactly as written"));

    /// <summary>Reads the value of <c>--ws-extended-connect</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The version, when accepted; empty otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadVersion(string argument, out string value)
    {
        var accepted = Versions.Contains(argument, StringComparer.Ordinal);
        value = accepted ? argument : string.Empty;

        return accepted ? null : UnknownVersion;
    }

    /// <summary>Refuses a version without a WebSocket listen URL, then <c>h3</c> without an <c>https</c> listen URL and <c>--http3</c>.</summary>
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
        if (commandLine.WsExtendedConnect.Count == 0)
        {
            return null;
        }

        if (!listenUrls.Any(listenUrl => listenUrl.Scheme is "ws" or "wss"))
        {
            return NeedsAWebSocketListenUrl;
        }

        if (!commandLine.WsExtendedConnect.Contains(Http3))
        {
            return null;
        }

        if (!listenUrls.Any(listenUrl => listenUrl.Scheme is "https"))
        {
            return Http3NeedsAnHttpsListenUrl;
        }

        return commandLine.Http3 ? null : Http3NeedsHttp3;
    }
}
