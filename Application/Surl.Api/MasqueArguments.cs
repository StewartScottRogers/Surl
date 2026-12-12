using System.Net;
using System.Net.Sockets;

namespace Surl.Api;

/// <summary>
/// Spells the MASQUE members of <see cref="SurlServerOptions"/> as <c>surl</c>'s own <c>--masque-*</c> options (ADR-0216
/// decision 7, BL-2797). A value that is no IPv4 address is an <see cref="ArgumentException"/>; every other refusal (a loopback
/// address, two equal addresses, no <c>masque</c> listen URL) is <c>surl</c>'s, as a start refusal.
/// </summary>
internal static class MasqueArguments
{
    /// <summary>Appends each <c>--masque-*</c> option whose member is given.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        AddValue(arguments, options.MasqueAddress, "--masque-address");
        AddValue(arguments, options.MasqueClientAddress, "--masque-client-address");
    }

    /// <summary>Refuses a <see cref="SurlServerOptions.MasqueAddress"/> or <see cref="SurlServerOptions.MasqueClientAddress"/> that is not an IPv4 address.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">A member is empty, white space or no IPv4 address.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        ThrowIfNotIpv4(options.MasqueAddress, nameof(options.MasqueAddress));
        ThrowIfNotIpv4(options.MasqueClientAddress, nameof(options.MasqueClientAddress));
    }

    private static void ThrowIfNotIpv4(string? address, string name)
    {
        if (address is not null && !(IPAddress.TryParse(address, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork))
        {
            throw new ArgumentException($"{name} must be an IPv4 address.", "options");
        }
    }

    private static void AddValue(List<string> arguments, string? value, string option)
    {
        if (value is not null)
        {
            arguments.AddRange([option, value]);
        }
    }
}
