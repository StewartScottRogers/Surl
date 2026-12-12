using System.Globalization;
using System.Net;
using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>
/// The checks <c>start_server</c> makes before it starts anything (ADR-0103 decision 4): <c>-K</c>/<c>--config</c>
/// refused outright, alone or in a short bundle, every listen URL on loopback unless the host allows otherwise, and every local path an
/// option names inside the host's root. The words are parsed as <c>surl</c> parses them, so a listen URL or a path
/// is checked however it was spelled.
/// </summary>
/// <param name="settings">The host's settings.</param>
/// <param name="confinement">Where local paths must lie.</param>
internal sealed class StartServerSafetyCheck(SurlMcpHostSettings settings, PathConfinement confinement)
{
    /// <summary>The rule a config file breaks.</summary>
    internal const string ConfigFileRule =
        "-K/--config is not accepted: a config file could name paths this host never checks";

    /// <summary>
    /// Says which rule <paramref name="listenUrls"/> and <paramref name="words"/> break, or returns
    /// <see langword="null"/> when they break none. An option among the listen URLs is refused: it would take as its
    /// value a word <c>Surl.Api</c> composes after the listen URLs (a <c>--set-cookie</c>), so <c>surl</c> would read
    /// other words than the ones checked here.
    /// </summary>
    /// <param name="listenUrls"><c>start_server</c>'s <c>listen_urls</c>, in order.</param>
    /// <param name="words"><c>start_server</c>'s <c>arguments</c>, in order.</param>
    /// <returns>The rule broken, or <see langword="null"/>.</returns>
    public string? FindRefusal(IReadOnlyList<string> listenUrls, IReadOnlyList<string> words)
    {
        var option = listenUrls.FirstOrDefault(listenUrl => listenUrl.StartsWith('-'));
        return option is null
            ? FindRefusal([.. listenUrls, .. words])
            : $"listen_urls holds {option}, which is an option; put options in arguments";
    }

    /// <summary>
    /// Says which rule <paramref name="words"/> break, or returns <see langword="null"/> when they break none. Words
    /// <c>surl</c> itself would refuse are left to <c>Surl.Api</c>, which refuses them with <c>surl</c>'s exit code.
    /// </summary>
    /// <param name="words">The listen URLs and the other options, as <c>surl</c>'s words, in order.</param>
    /// <returns>The rule broken, or <see langword="null"/>.</returns>
    public string? FindRefusal(IReadOnlyList<string> words)
    {
        // Every extended scheme with a default port is accepted here; mcp+stdio: has none, so it is left
        // unparsed to Surl.Api, which refuses it with FailedInit. The parse reads no config file but says
        // whether it was asked to, which catches a -K inside a short bundle (-sKsurl.conf).
        var configFiles = new ConfigFileReadRecorder();
        var commandLine = CommandLineParser.Parse(words, ExtendedSchemeDefaultPorts.Schemes, configFiles).CommandLine;
        if (configFiles.WasReadRequested || words.Any(IsConfigFileOption))
        {
            return ConfigFileRule;
        }

        var hostOwnedFileOption = words.Select(FindHostOwnedFileOption).FirstOrDefault(option => option is not null);
        if (hostOwnedFileOption is not null)
        {
            return $"{hostOwnedFileOption} is not accepted: surl-mcp writes each server's log to its own standard error; "
                + "use get_exchanges and get_events to see what a client sent";
        }

        return commandLine is null
            ? null
            : FindListenHostRefusal(commandLine) ?? FindForwardingDestinationRefusal(commandLine)
                ?? FindProxyAllowedOriginRefusal(commandLine) ?? FindNamedPipeRefusal(commandLine) ?? FindPathRefusal(commandLine);
    }

    /// <summary>
    /// The relay-target rule (ADR-0216 decision 3, ADR-0088): a <c>--proxy-allow-origin</c> that admits anything but loopback
    /// (<c>*</c>, or a range outside loopback) lets a proxy, SOCKS or MASQUE server reach other hosts, so it is refused
    /// unless the host allows non-loopback, as a non-loopback listen URL is.
    /// </summary>
    /// <param name="commandLine">The parsed words.</param>
    /// <returns>The rule broken, or <see langword="null"/>.</returns>
    internal string? FindProxyAllowedOriginRefusal(SurlCommandLine commandLine)
    {
        var nonLoopback = commandLine.ProxyAllowedOrigins.FirstOrDefault(origin => !IsLoopbackDestination(origin.ToString()));
        return nonLoopback is null || settings.AllowNonLoopback
            ? null
            : $"the proxy origin {nonLoopback} is not loopback; only whoever starts surl-mcp can allow it, with --allow-non-loopback";
    }

    /// <summary>
    /// The pipe-name rule (ADR-0217 decision 10): a <c>--named-pipe</c> is local (its security descriptor admits only the
    /// process token's owner and remote clients are rejected), but a fixed name is the one thing outside the host's path
    /// confinement an agent could use to shadow another program's pipe, so only <c>*</c> (a name <c>surl</c> chooses) and
    /// names under <c>surl-</c> (matched without regard to case, as the pipe namespace is) are accepted unless the host allows
    /// non-loopback.
    /// </summary>
    /// <param name="commandLine">The parsed words.</param>
    /// <returns>The rule broken, or <see langword="null"/>.</returns>
    internal string? FindNamedPipeRefusal(SurlCommandLine commandLine)
    {
        var pipe = commandLine.NamedPipe;
        var isAllowedName = pipe is null
            || pipe.IsChosenName
            || pipe.Name.StartsWith(AgentPipeNamePrefix, StringComparison.OrdinalIgnoreCase);
        return isAllowedName || settings.AllowNonLoopback
            ? null
            : $"the pipe name {pipe!.Name} is not * or under {AgentPipeNamePrefix}; only whoever starts surl-mcp can allow it, with --allow-non-loopback";
    }

    /// <summary>The prefix a fixed pipe name must have for an agent to start a server on it.</summary>
    internal const string AgentPipeNamePrefix = "surl-";

    /// <summary>Whether <paramref name="host"/> is loopback:<c>localhost</c>, an address in <c>127.0.0.0/8</c>, or <c>::1</c>.</summary>
    /// <param name="host">The host as a listen URL gives it, without IPv6 brackets.</param>
    /// <returns><see langword="true"/> when it is loopback.</returns>
    internal static bool IsLoopback(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));

    private static readonly string[] HostOwnedFileOptions = ["--log-file", "--trace", "--trace-ascii"];

    /// <summary>The host-owned file option <paramref name="word"/> spells, as <c>--name</c> or <c>--name=value</c>, or null.</summary>
    private static string? FindHostOwnedFileOption(string word) =>
        HostOwnedFileOptions.FirstOrDefault(option =>
            word == option || word.StartsWith(option + "=", StringComparison.Ordinal));

    private static bool IsConfigFileOption(string word) =>
        word == "--config" || word.StartsWith("--config=", StringComparison.Ordinal) || word.StartsWith("-K", StringComparison.Ordinal);

    /// <summary>
    /// The listen-host rule: every listen URL and every proxy listen URL (<c>--proxy</c>, ADR-0088 decision 7) is
    /// local unless the host allows otherwise.
    /// </summary>
    /// <param name="commandLine">The parsed words.</param>
    /// <returns>The rule broken, or <see langword="null"/>.</returns>
    internal string? FindListenHostRefusal(SurlCommandLine commandLine)
    {
        var nonLoopback = commandLine.ListenUrls.Concat(commandLine.ProxyListenUrls).FirstOrDefault(listenUrl => !IsLocal(listenUrl));
        if (nonLoopback is null || settings.AllowNonLoopback)
        {
            return null;
        }

        var reaches = nonLoopback.VmSocket is { } vmSocket
            ? $"the VM socket {vmSocket.VmSocketText} reaches other partitions, not only this one"
            : $"the listen host {nonLoopback.Host} is not loopback";
        return $"{reaches}; only whoever starts surl-mcp can allow it, with --allow-non-loopback";
    }

    /// <summary>
    /// The forwarding rule (ADR-0051 Amendment 3 decision 7): a <c>--tcp-forwarding-destination</c> that names anything
    /// but loopback is refused unless the host allows non-loopback, as a non-loopback listen URL is.
    /// </summary>
    /// <param name="commandLine">The parsed words.</param>
    /// <returns>The rule broken, or <see langword="null"/>.</returns>
    internal string? FindForwardingDestinationRefusal(SurlCommandLine commandLine)
    {
        var nonLoopback = commandLine.TcpForwardingDestinations.FirstOrDefault(destination => !IsLoopbackDestination(destination));
        return nonLoopback is null || settings.AllowNonLoopback
            ? null
            : $"the forwarding destination {nonLoopback} is not loopback; only whoever starts surl-mcp can allow it, with --allow-non-loopback";
    }

    /// <summary>
    /// Whether <paramref name="destination"/> (<c>--tcp-forwarding-destination</c>'s grammar) names only loopback hosts:
    /// not <c>*</c>, and a host that is <c>localhost</c>, an address in <c>127.0.0.0/8</c> or <c>::1</c>, with a range no
    /// wider than that.
    /// </summary>
    /// <param name="destination">The destination text.</param>
    /// <returns><see langword="true"/> when it is loopback.</returns>
    internal static bool IsLoopbackDestination(string destination)
    {
        var host = HostOfDestination(destination);
        var slash = host.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return IsLoopback(host);
        }

        return IsLoopback(host[..slash])
            && int.TryParse(host[(slash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var prefix)
            && prefix >= (host.Contains(':', StringComparison.Ordinal) ? 128 : 8);
    }

    // The host with any /prefix, without brackets or ports: [::1]:80 is ::1, db.test:5432 is db.test, a bare IPv6 stays whole.
    private static string HostOfDestination(string destination)
    {
        if (destination.StartsWith('['))
        {
            var close = destination.IndexOf(']', StringComparison.Ordinal);
            return close < 0 ? destination : destination[1..close];
        }

        return destination.Count(letter => letter == ':') == 1 ? destination[..destination.IndexOf(':', StringComparison.Ordinal)] : destination;
    }

    private string? FindPathRefusal(SurlCommandLine commandLine) =>
        CommandLinePathMembers.PathsOf(commandLine)
            .Select(named => confinement.FindRefusal(named.OptionName, named.Path))
            .FirstOrDefault(refusal => refusal is not null);

    /// <summary>
    /// Whether <paramref name="listenUrl"/> listens only locally: on a Unix domain socket, on a named pipe (ADR-0217 decision 10), on a
    /// VM socket that reaches only this partition (<c>hyperv:loopback:...</c>, <c>vsock:local:...</c>; ADR-0218 decision 7: every
    /// other endpoint reaches a VM, the host or every partition, whatever its listen URL's host says), or on a loopback host.
    /// </summary>
    /// <param name="listenUrl">The parsed listen URL.</param>
    /// <returns><see langword="true"/> when it is local.</returns>
    internal static bool IsLocal(ListenUrl listenUrl) =>
        listenUrl.VmSocket is { } vmSocket
            ? vmSocket.ReachesOnlyThisPartition
            : listenUrl.UnixSocket is not null || listenUrl.NamedPipe is not null || IsLoopback(listenUrl.Host);
}
