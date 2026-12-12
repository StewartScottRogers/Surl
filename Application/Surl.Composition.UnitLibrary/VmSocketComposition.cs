using Surl.Cli;
using Surl.Output;

namespace Surl.Composition;

/// <summary>
/// The start-up warning for <c>--vm-socket</c> forms that accept connections from every partition (ADR-0218 decision 6).
/// Binding the socket is <c>Surl.Networking</c>'s, and <c>surl</c> never reads or writes the registry.
/// </summary>
internal static class VmSocketComposition
{
    /// <summary>Writes the warning, from the info level up, when the endpoint is a <c>hyperv:any:...</c> or <c>vsock:any:...</c> one.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarning(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || commandLine.VmSocket is not { AcceptsEveryPartition: true } vmSocket)
        {
            return;
        }

        log.WriteLine($"surl: warning: --vm-socket {vmSocket.VmSocketText} accepts connections from every partition");
    }
}
