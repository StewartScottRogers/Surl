using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads the <c>--masque-address</c> and <c>--masque-client-address</c> options by ADR-0216 decision 7 and checks them with
/// each other and the listen URLs. Both are IPv4 addresses a CONNECT-IP tunnel can use; every refusal is
/// <see cref="SurlExitCode.FailedInit"/> and a reason is a fixed text.
/// </summary>
internal static class MasqueOptionReader
{
    /// <summary>The scheme a listen URL names the MASQUE proxy by (ADR-0216 decision 3).</summary>
    public const string Scheme = "masque";

    /// <summary>The proxy's own tunnel address unless <c>--masque-address</c> gives another.</summary>
    public static readonly IPAddress DefaultAddress = IPAddress.Parse("10.78.0.1");

    /// <summary>The address <c>ADDRESS_ASSIGN</c> gives the client unless <c>--masque-client-address</c> gives another.</summary>
    public static readonly IPAddress DefaultClientAddress = IPAddress.Parse("10.78.0.2");

    /// <summary>An address that is not an IPv4 address.</summary>
    public const string BadAddress = "the address must be an IPv4 address";

    /// <summary>An address that is loopback, unspecified, broadcast, multicast or link-local.</summary>
    public const string UnusableAddress = "the address must not be loopback, unspecified, broadcast, multicast or link-local";

    /// <summary>A <c>--masque-*</c> option with no <c>masque</c> listen URL.</summary>
    public const string NeedsAListenUrl = "(2) the --masque-* options need a masque:// listen URL";

    /// <summary>The proxy's address and the client's address being one address.</summary>
    public const string AddressesAreEqual = "(2) --masque-address and --masque-client-address: the two addresses must differ";

    /// <summary><see cref="ReadAddress"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<IPAddress> Address = new(
        ReadAddress,
        new("address", "an IPv4 address that is not loopback, unspecified, broadcast, multicast or link-local"));

    /// <summary>Reads a MASQUE tunnel address: an IPv4 address a tunnel can use.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The address, when accepted; the unspecified address otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadAddress(string argument, out IPAddress value)
    {
        value = IPAddress.Any;
        if (!IPAddress.TryParse(argument, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return BadAddress;
        }

        if (IsUnusable(address))
        {
            return UnusableAddress;
        }

        value = address;
        return null;
    }

    /// <summary>
    /// Refuses the <c>--masque-*</c> options that cannot work together, in this order: either of them without a
    /// <c>masque</c> listen URL, then the two addresses, each as given or by default, being equal.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <param name="listenUrls">Every listen URL the line serves.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls)
    {
        if (commandLine.MasqueAddress is null && commandLine.MasqueClientAddress is null)
        {
            return null;
        }

        if (!listenUrls.Any(listenUrl => listenUrl.Scheme == Scheme))
        {
            return new CommandLineFailure(SurlExitCode.FailedInit, NeedsAListenUrl);
        }

        var areEqual = (commandLine.MasqueAddress ?? DefaultAddress).Equals(commandLine.MasqueClientAddress ?? DefaultClientAddress);
        return areEqual ? new CommandLineFailure(SurlExitCode.FailedInit, AddressesAreEqual) : null;
    }

    private static bool IsUnusable(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.Broadcast)
            || bytes[0] is >= 224 and <= 239
            || (bytes[0] == 169 && bytes[1] == 254);
    }
}
