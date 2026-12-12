using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads <c>--otlp-path-prefix</c> and checks <c>--otlp-receiver</c> and the prefix against the rest of the line by ADR-0212 decision 2.
/// Every refusal is <see cref="SurlExitCode.FailedInit"/>, reads <c>option &lt;name&gt;: &lt;reason&gt;</c> and is a fixed text.
/// </summary>
internal static class OtlpReceiverOptionReader
{
    /// <summary>The most bytes a prefix may hold (before its trailing <c>/</c> is dropped).</summary>
    public const int MaxPrefixBytes = 128;

    /// <summary>The refusal of a prefix that is not a plain path.</summary>
    public const string BadPrefix =
        "must start with /, hold only printable ASCII with no ?, #, .. segment or %, and be at most 128 bytes";

    /// <summary>The refusal of <c>--otlp-receiver</c> with no <c>http</c> or <c>https</c> listen URL.</summary>
    public const string NeedsAnHttpListenUrl = "option --otlp-receiver: needs an HTTP listen URL";

    /// <summary>The refusal of <c>--otlp-path-prefix</c> without <c>--otlp-receiver</c>.</summary>
    public const string PrefixNeedsReceiver = "option --otlp-path-prefix: needs --otlp-receiver";

    /// <summary><see cref="ReadPrefix"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> PathPrefix = new(
        ReadPrefix,
        new("path", "a path starting with /, at most 128 printable ASCII bytes with no ?, #, .. segment or %; a trailing / is dropped"));

    /// <summary>Reads the prefix of <c>--otlp-path-prefix</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The prefix without its trailing <c>/</c>; empty when refused.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadPrefix(string argument, out string value)
    {
        value = string.Empty;
        if (!IsPlainPath(argument))
        {
            return BadPrefix;
        }

        value = argument.EndsWith('/') ? argument[..^1] : argument;

        return null;
    }

    /// <summary>Refuses the receiver without an HTTP listen URL, then a prefix without the receiver.</summary>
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
        if (!commandLine.OtlpReceiver)
        {
            return commandLine.OtlpPathPrefix is null ? null : PrefixNeedsReceiver;
        }

        return listenUrls.Any(listenUrl => listenUrl.Scheme is "http" or "https") ? null : NeedsAnHttpListenUrl;
    }

    private static bool IsPlainPath(string path) =>
        path.Length is >= 1 and <= MaxPrefixBytes
        && path[0] == '/'
        && path.All(character => character is > ' ' and < '\u007f')
        && path.IndexOfAny(['?', '#', '%']) < 0
        && !path.Split('/').Contains("..", StringComparer.Ordinal);
}
