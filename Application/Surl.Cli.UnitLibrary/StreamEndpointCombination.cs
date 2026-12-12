using System.Collections.Frozen;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Checks the local stream endpoint options, <c>--unix-socket</c>, <c>--abstract-unix-socket</c> and
/// <c>--named-pipe</c>, once the whole command line is read (ADR-0094, decisions 1 and 2; ADR-0217,
/// decision 3), and moves the endpoint onto the one listen URL they serve.
/// </summary>
internal static class StreamEndpointCombination
{
    /// <summary>
    /// The schemes whose servers listen on UDP, which a local stream endpoint cannot carry: <c>tftp</c>,
    /// and the extended <c>coap</c>, <c>coaps</c> and <c>dns</c> (whose server answers on UDP
    /// beside TCP) (ADR-0094, decision 2).
    /// </summary>
    public static readonly FrozenSet<string> DatagramSchemes =
        FrozenSet.Create(StringComparer.Ordinal, "tftp", "coap", "coaps", "dns");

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

        if (commandLine.NamedPipe is not null && commandLine.UnixSocket is { } unixSocket)
        {
            return Refused(optionName, $"cannot be used with {UnixSocketOptionName(unixSocket)}");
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
    /// the one listen URL with its <see cref="ListenUrl.UnixSocket"/> or <see cref="ListenUrl.NamedPipe"/> set.
    /// </summary>
    /// <param name="commandLine">The command line read, past <see cref="Refuse"/>.</param>
    /// <param name="listenUrls">The listen URLs given.</param>
    /// <returns>The listen URLs to serve.</returns>
    public static IReadOnlyList<ListenUrl> Apply(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls) =>
        OptionName(commandLine) is null
            ? [.. listenUrls]
            : [listenUrls[0] with { UnixSocket = commandLine.UnixSocket, NamedPipe = commandLine.NamedPipe }];

    // The option that set the endpoint: --named-pipe when one is given, else the Unix socket's own; null for neither.
    private static string? OptionName(SurlCommandLine commandLine) =>
        commandLine.NamedPipe is not null
            ? "--named-pipe"
            : commandLine.UnixSocket is { } unixSocket ? UnixSocketOptionName(unixSocket) : null;

    private static string UnixSocketOptionName(UnixSocketAddress unixSocket) =>
        unixSocket.IsAbstract ? "--abstract-unix-socket" : "--unix-socket";

    // Refuses the one listen URL's scheme, or --http3, where a stream endpoint cannot serve it.
    private static CommandLineFailure? RefuseScheme(SurlCommandLine commandLine, string scheme, string optionName)
    {
        if (DatagramSchemes.Contains(scheme))
        {
            return Refused(optionName, $"{scheme} listens on UDP");
        }

        return commandLine.Http3 ? Refused(optionName, "--http3 listens on UDP") : null;
    }

    private static CommandLineFailure Refused(string optionName, string reason) =>
        new(SurlExitCode.FailedInit, $"option {optionName}: {reason}", FollowedByTryHelpLine: true);
}
