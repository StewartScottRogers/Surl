using Surl.Cli;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ssh;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--allow-tcp-forwarding</c> and <c>--tcp-forwarding-destination</c> (ADR-0051 Amendment 3 decisions 3
/// and 5): the SSH server's <see cref="SshTcpForwarding"/> over its own origin connector, and the start warnings.
/// </summary>
internal static class TcpForwardingComposition
{
    private const string WarningPrefix = "surl: warning: ";

    /// <summary>
    /// The rule a forwarding connector applies to the addresses a destination resolves to: loopback only, widened by
    /// every address range listed, or every address when <c>*</c> is listed (a listed name widens nothing).
    /// </summary>
    internal static AllowedOriginRule ComposeAllowedOriginRule(SshForwardingRule rule)
    {
        if (rule.AdmitsEveryDestination)
        {
            return AllowedOriginRule.EveryAddress;
        }

        var connectorRule = AllowedOriginRule.LoopbackOnly;
        foreach (var (network, prefixLength) in rule.ListedAddressRanges)
        {
            connectorRule = connectorRule.WithRange(network, prefixLength);
        }

        return connectorRule;
    }

    /// <summary>
    /// The forwarding the SSH server is given: the rule the destinations make and a connector over its address rule;
    /// <see langword="null"/> without <c>--allow-tcp-forwarding</c>.
    /// </summary>
    internal static SshTcpForwarding? Compose(SurlCommandLine commandLine, Func<AllowedOriginRule, IOriginConnector> createConnector)
    {
        if (!commandLine.AllowTcpForwarding)
        {
            return null;
        }

        var rule = SshForwardingRule.LoopbackOnly;
        foreach (var destination in commandLine.TcpForwardingDestinations)
        {
            // The parser has refused a destination the rule does not read, so each one widens it.
            rule = rule.TryWithDestination(destination, out var widened) ? widened : rule;
        }

        return new SshTcpForwarding(rule, createConnector(ComposeAllowedOriginRule(rule)));
    }

    /// <summary>
    /// Writes the loosening warnings, from the info level up: one for the switch, one per destination. A listed name
    /// also has to resolve to an address the connector's rule admits, and its warning says so.
    /// </summary>
    internal static void WriteLooseningWarnings(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || !commandLine.AllowTcpForwarding)
        {
            return;
        }

        log.WriteLine(WarningPrefix + "--allow-tcp-forwarding: a logged-in SSH client may open TCP connections to loopback");
        foreach (var destination in commandLine.TcpForwardingDestinations)
        {
            var reach = destination == "*" ? "to every host and port" : $"to {destination}{AddressConditionOf(destination)}";
            log.WriteLine(
                WarningPrefix + $"--tcp-forwarding-destination {destination}: a logged-in SSH client may also open TCP connections {reach}");
        }
    }

    // A destination other than "*" that lists no address range is a name, and listing a name widens no address.
    private static string AddressConditionOf(string destination) =>
        SshForwardingRule.LoopbackOnly.TryWithDestination(destination, out var alone) && alone.ListedAddressRanges.Count == 0
            ? ", but only at an address it resolves to that is loopback or listed too"
            : string.Empty;
}
