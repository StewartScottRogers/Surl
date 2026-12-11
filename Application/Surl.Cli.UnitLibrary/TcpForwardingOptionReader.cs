using Surl.Protocol.Abstractions;
using Surl.Protocol.Ssh;

namespace Surl.Cli;

/// <summary>
/// Checks <c>--allow-tcp-forwarding</c> and <c>--tcp-forwarding-destination</c> by ADR-0051 Amendment 3 decisions 1
/// and 2: a destination is read by <see cref="SshForwardingRule"/>, the SSH server's own grammar, and is refused
/// when it is not one; a destination without the switch is refused, because a list that silently did nothing would
/// hide a mistake. Every refusal is <see cref="SurlExitCode.FailedInit"/>, before anything starts.
/// </summary>
internal static class TcpForwardingOptionReader
{
    /// <summary><c>--tcp-forwarding-destination</c> without <c>--allow-tcp-forwarding</c>.</summary>
    public const string DestinationNeedsTheSwitch = "(2) --tcp-forwarding-destination needs --allow-tcp-forwarding";

    /// <summary>A <c>--tcp-forwarding-destination</c> argument that is not a destination.</summary>
    public const string NotADestination = "(2) --tcp-forwarding-destination: not a destination";

    /// <summary><see cref="OptionArgumentReader.ReadPath"/>'s reading of a non-empty argument and its argument type (ADR-0046 decision 5).</summary>
    public static readonly OptionArgumentReading<string> Destination =
        new(OptionArgumentReader.ReadPath, new(
            "destination",
            "* for every host and port, or host[:ports]: a DNS name, an IPv4 or IPv6 address (in brackets when ports follow) or an address/prefix, "
            + "and ports as one port, low-high or *, 1 to 65535; no ports is any port"));

    /// <summary>
    /// Refuses the first destination that is not one, then any destination given without the switch.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine)
    {
        if (commandLine.TcpForwardingDestinations.Any(destination => !SshForwardingRule.LoopbackOnly.TryWithDestination(destination, out _)))
        {
            return new CommandLineFailure(SurlExitCode.FailedInit, NotADestination);
        }

        return commandLine.TcpForwardingDestinations.Count > 0 && !commandLine.AllowTcpForwarding
            ? new CommandLineFailure(SurlExitCode.FailedInit, DestinationNeedsTheSwitch)
            : null;
    }
}
