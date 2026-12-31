using System.Security.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Checks the Encrypted Client Hello options once the whole command line is read (ADR-0240 decision 1):
/// <c>--ech-key</c> and <c>--throwaway-ech-key</c> exclude each other, and neither can be used with
/// TLS-SRP, which is TLS 1.2, or with a <c>--tls-max</c> below 1.3. Each refusal is
/// <see cref="SurlExitCode.FailedInit"/> followed by the try-help line.
/// </summary>
internal static class EchCombination
{
    /// <summary>
    /// Refuses the first ECH combination that cannot work, in this order: both options, then either with
    /// TLS-SRP, then either with <c>--tls-max</c> below 1.3. Null when none is, and whenever neither is given.
    /// </summary>
    /// <param name="commandLine">The command line read so far.</param>
    /// <returns>The refusal, naming the option at fault, or <see langword="null"/>.</returns>
    public static CommandLineFailure? Refuse(SurlCommandLine commandLine)
    {
        var hasKeyFile = commandLine.EchKeyFiles.Count > 0;
        var hasThrowawayKey = commandLine.ThrowawayEchKeyPublicName is not null;
        if (!hasKeyFile && !hasThrowawayKey)
        {
            return null;
        }

        var reason = FindReason(commandLine, hasKeyFile && hasThrowawayKey);
        if (reason is null)
        {
            return null;
        }

        var optionName = hasThrowawayKey ? "--throwaway-ech-key" : "--ech-key";
        return new(SurlExitCode.FailedInit, $"option {optionName}: {reason}", FollowedByTryHelpLine: true);
    }

    private static string? FindReason(SurlCommandLine commandLine, bool hasBothKeys)
    {
        if (hasBothKeys)
        {
            return "cannot be used with --ech-key";
        }

        if (commandLine.ServesTlsSrp)
        {
            return "cannot be used with TLS-SRP";
        }

        return commandLine.HighestTlsVersion < SslProtocols.Tls13 ? "cannot be used with --tls-max below 1.3" : null;
    }
}
