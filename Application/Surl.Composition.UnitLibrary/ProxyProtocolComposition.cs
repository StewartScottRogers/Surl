using Surl.Cli;
using Surl.Output;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--haproxy-protocol</c> (ADR-0239 decision 1): whether the serving engine reads a PROXY protocol header
/// on each connection, and the start warning. The control listener's engine never reads one.
/// </summary>
internal static class ProxyProtocolComposition
{
    /// <summary>Whether the protocol listeners' engine reads a PROXY protocol header; only with the option.</summary>
    internal static bool ReadsHeader(SurlCommandLine commandLine) => commandLine.HaproxyProtocol;

    /// <summary>Writes the loosening warning, from the info level up, when the option is on.</summary>
    internal static void WriteLooseningWarning(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || !commandLine.HaproxyProtocol)
        {
            return;
        }

        log.WriteLine(
            "surl: warning: --haproxy-protocol: the client address each connection claims in its PROXY protocol header is believed; let only your proxy reach these listeners");
    }
}
