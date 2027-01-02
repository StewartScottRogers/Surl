using System.Collections.Frozen;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Checks the stream endpoint options, <c>--unix-socket</c>, <c>--abstract-unix-socket</c>,
/// <c>--named-pipe</c> and <c>--vm-socket</c>, once the whole command line is read (ADR-0094, decisions 1 and 2;
/// ADR-0217, decision 3; ADR-0218, decision 2), and moves the endpoint onto the one listen URL they serve.
/// </summary>
internal static class StreamEndpointCombination
{
    /// <summary>
    /// The schemes whose servers listen on UDP whatever the options say, which a local stream endpoint cannot
    /// carry: <c>tftp</c>, and the extended <c>coap</c>, <c>coaps</c>, <c>webtransport</c> and <c>wireguard</c>,
    /// which listen on UDP only, and <c>dns</c> and <c>masque</c>, whose servers answer on UDP beside TCP
    /// (ADR-0094, decision 2 and amendment 1). <c>syslog</c> is not here, because <c>--syslog-transport</c>
    /// decides whether it listens on UDP.
    /// </summary>
    public static readonly FrozenSet<string> DatagramSchemes =
        FrozenSet.Create(StringComparer.Ordinal, "tftp", "coap", "coaps", "dns", "masque", "webtransport", "wireguard");

    /// <summary>
    /// Refuses a stream endpoint given together with another one, with a <c>-x</c>/<c>--proxy</c>
    /// listen URL (ADR-0088 amendment 7), with more than one listen URL, with a scheme that listens on
    /// UDP, or with <c>--http3</c>, in that order, each <see cref="SurlExitCode.FailedInit"/> followed
    /// by the try-help line; null otherwise, and whenever no stream endpoint is given.
    /// </summary>
    /// <param name="commandLine">The command line read so far.</param>
    /// <param name="listenUrls">The listen URLs given.</param>
    /// <returns>The refusal, naming the option that set the endpoint last, or <see langword="null"/>.</returns>
    public static CommandLineFailure? Refuse(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls)
    {
        if (OptionName(commandLine) is not { } optionName)
        {
            return null;
        }

        if (OtherOptionName(commandLine) is { } otherOptionName)
        {
            return Refused(optionName, $"cannot be used with {otherOptionName}");
        }

        if (commandLine.ProxyListenUrls.Count > 0)
        {
            return Refused(optionName, "cannot be used with --proxy");
        }

        return listenUrls.Count > 1
            ? Refused(optionName, $"serves one listen URL, and {listenUrls.Count} were given")
            : RefuseScheme(commandLine, listenUrls[0].Scheme, optionName);
    }

    /// <summary>
    /// The listen URLs to serve: <paramref name="listenUrls"/> as given, or, with a stream endpoint,
    /// the one listen URL with its <see cref="ListenUrl.UnixSocket"/>, <see cref="ListenUrl.NamedPipe"/> or <see cref="ListenUrl.VmSocket"/> set.
    /// </summary>
    /// <param name="commandLine">The command line read, past <see cref="Refuse"/>.</param>
    /// <param name="listenUrls">The listen URLs given.</param>
    /// <returns>The listen URLs to serve.</returns>
    public static IReadOnlyList<ListenUrl> Apply(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls) =>
        OptionName(commandLine) is null
            ? [.. listenUrls]
            : [listenUrls[0] with { UnixSocket = commandLine.UnixSocket, NamedPipe = commandLine.NamedPipe, VmSocket = commandLine.VmSocket }];

    // The option that set the endpoint: --vm-socket when one is given, else --named-pipe, else the Unix socket's own; null for none.
    private static string? OptionName(SurlCommandLine commandLine) =>
        commandLine.VmSocket is not null
            ? "--vm-socket"
            : commandLine.NamedPipe is not null
                ? "--named-pipe"
                : commandLine.UnixSocket is { } unixSocket ? UnixSocketOptionName(unixSocket) : null;

    // The option given beside the one OptionName names, in the same order of precedence; null when only one is given.
    private static string? OtherOptionName(SurlCommandLine commandLine)
    {
        if (commandLine.VmSocket is not null && commandLine.NamedPipe is not null)
        {
            return "--named-pipe";
        }

        var hasLaterOption = commandLine.VmSocket is not null || commandLine.NamedPipe is not null;

        return hasLaterOption && commandLine.UnixSocket is { } unixSocket ? UnixSocketOptionName(unixSocket) : null;
    }

    private static string UnixSocketOptionName(UnixSocketAddress unixSocket) =>
        unixSocket.IsAbstract ? "--abstract-unix-socket" : "--unix-socket";

    // syslog listens on UDP only while --syslog-transport names udp, which it does by default (ADR-0232, decision 2).
    private static bool ListensOnUdp(SurlCommandLine commandLine, string scheme) =>
        DatagramSchemes.Contains(scheme) || (scheme == "syslog" && commandLine.SyslogTransports.Contains("udp"));

    // Refuses the one listen URL's scheme, or --http3, where a stream endpoint cannot serve it.
    private static CommandLineFailure? RefuseScheme(SurlCommandLine commandLine, string scheme, string optionName)
    {
        if (ListensOnUdp(commandLine, scheme))
        {
            return Refused(optionName, $"{scheme} listens on UDP");
        }

        return commandLine.Http3 ? Refused(optionName, "--http3 listens on UDP") : null;
    }

    private static CommandLineFailure Refused(string optionName, string reason) =>
        new(SurlExitCode.FailedInit, $"option {optionName}: {reason}", FollowedByTryHelpLine: true);
}
