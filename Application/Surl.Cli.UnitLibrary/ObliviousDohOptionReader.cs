using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Checks the <c>--odoh-*</c> options with each other and the listen URLs by ADR-0222 decision 6. Every refusal is
/// <see cref="SurlExitCode.FailedInit"/> (the extended server being off is <see cref="SurlExitCode.UnsupportedProtocol"/>), names an
/// option and never a key, a seed or a key file path: a reason is a fixed text.
/// </summary>
internal static class ObliviousDohOptionReader
{
    /// <summary>The scheme whose DNS over HTTPS listener serves Oblivious DoH.</summary>
    public const string Scheme = "dns";

    /// <summary>The <c>--dns-transport</c> word that makes a <c>dns</c> listen URL serve DNS over HTTPS.</summary>
    public const string HttpsTransport = "https";

    /// <summary>The reason a <c>--odoh-key</c> or <c>--odoh-seed</c> given a second time is refused.</summary>
    public const string GivenTwice = "was given twice";

    /// <summary>The text of the refusal when the extended DNS server is not served (the start has no <c>dns</c> scheme).</summary>
    public const string ExtensionsOff = "(1) Protocol \"dns\" not supported";

    /// <summary>The long names of the options that take a value and may be given once.</summary>
    public static bool IsGivenOnce(string longName) => longName is "odoh-key" or "odoh-seed";

    /// <summary>
    /// Refuses, in this order: any <c>--odoh-*</c> option when the <c>dns</c> scheme is not served, any without a <c>dns</c> listen URL that
    /// serves <c>https</c>, <c>--odoh-key</c> or <c>--odoh-seed</c> without <c>--odoh-target</c>, then <c>--odoh-proxy-insecure</c>
    /// without <c>--odoh-proxy</c>.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <param name="listenUrls">Every listen URL the line serves.</param>
    /// <param name="extendedSchemes">The schemes the extended servers of this start claim.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(
        SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls, IReadOnlyCollection<string> extendedSchemes)
    {
        var given = FindGivenOption(commandLine);
        if (given is null)
        {
            return null;
        }

        if (!extendedSchemes.Contains(Scheme, StringComparer.Ordinal))
        {
            return new CommandLineFailure(SurlExitCode.UnsupportedProtocol, ExtensionsOff);
        }

        var reason = FindReason(commandLine, listenUrls);

        return reason is null ? null : new CommandLineFailure(SurlExitCode.FailedInit, $"(2) {reason}");
    }

    private static string? FindReason(SurlCommandLine commandLine, IReadOnlyList<ListenUrl> listenUrls)
    {
        if (!commandLine.DnsTransports.Contains(HttpsTransport) || !listenUrls.Any(listenUrl => listenUrl.Scheme == Scheme))
        {
            return $"{FindGivenOption(commandLine)}: needs a dns listen URL that serves https (--dns-transport https)";
        }

        if (!commandLine.OdohTarget && commandLine.OdohKeyFile is not null)
        {
            return "--odoh-key: needs --odoh-target";
        }

        if (!commandLine.OdohTarget && commandLine.OdohSeed is not null)
        {
            return "--odoh-seed: needs --odoh-target";
        }

        return commandLine.OdohProxyInsecure && !commandLine.OdohProxy ? "--odoh-proxy-insecure: needs --odoh-proxy" : null;
    }

    private static string? FindGivenOption(SurlCommandLine commandLine) =>
        commandLine.OdohTarget ? "--odoh-target"
        : commandLine.OdohProxy ? "--odoh-proxy"
        : commandLine.OdohKeyFile is not null ? "--odoh-key"
        : commandLine.OdohSeed is not null ? "--odoh-seed"
        : commandLine.OdohProxyInsecure ? "--odoh-proxy-insecure"
        : null;
}
