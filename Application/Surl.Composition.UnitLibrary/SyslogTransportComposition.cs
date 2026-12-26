using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// What the composition does to <c>syslog</c> and <c>syslogs</c> listen URLs (ADR-0232 decisions 2 and 3): each
/// <c>syslog</c> one is bound on the carriers <c>--syslog-transport</c> names, and a listen URL nobody may send to
/// is refused. <c>syslogs</c> is TLS over TCP whatever the option says.
/// </summary>
public static class SyslogTransportComposition
{
    private const string SyslogScheme = "syslog";
    private const string SyslogsScheme = "syslogs";
    private const string Udp = "udp";
    private const string Tcp = "tcp";

    /// <summary>
    /// Finds the first listen URL, in command-line order, that nobody may send to: a <c>syslog</c> one without
    /// <c>--allow-anonymous</c>, since syslog has no login, or a <c>syslogs</c> one without it and without
    /// <c>--cacert</c>, whose client certificate would identify the sender.
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns>The text after <c>surl: </c> (exit 2), or <see langword="null"/> when every listen URL may be sent to.</returns>
    public static string? FindRefusal(SurlCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        return commandLine.AllowAnonymous
            ? null
            : commandLine.ListenUrls.Select(listenUrl => RefusalOf(commandLine, listenUrl.Scheme)).FirstOrDefault(refusal => refusal is not null);
    }

    /// <summary>
    /// Limits each <c>syslog</c> listen URL of <paramref name="commandLine"/> to the carriers
    /// <c>--syslog-transport</c> names; the default <c>udp,tcp</c> leaves it on both, on one port.
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns>The command line with its <c>syslog</c> listen URLs limited.</returns>
    public static SurlCommandLine ExpandSyslogListenUrls(SurlCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        var only = OnlyTransportOf(commandLine.SyslogTransports);
        return commandLine with
        {
            ListenUrls =
            [
                .. commandLine.ListenUrls.Select(listenUrl =>
                    listenUrl.Scheme == SyslogScheme ? listenUrl with { OnlyTransport = only } : listenUrl),
            ],
        };
    }

    private static ListenTransport? OnlyTransportOf(IReadOnlyList<string> transports) =>
        !transports.Contains(Tcp) ? ListenTransport.Datagrams
        : !transports.Contains(Udp) ? ListenTransport.Connections
        : null;

    private static string? RefusalOf(SurlCommandLine commandLine, string scheme) =>
        scheme switch
        {
            SyslogScheme => "(2) syslog:// needs --allow-anonymous: nobody can log in over it",
            SyslogsScheme when commandLine.CaCertificateFile is null => "(2) syslogs:// needs --cacert or --allow-anonymous",
            _ => null,
        };
}
