using System.Globalization;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads <c>--resumable-upload-lifetime</c> and checks <c>--resumable-uploads</c> and the lifetime against the rest of the line by
/// ADR-0221 decision 2. Every refusal is <see cref="SurlExitCode.FailedInit"/>, reads <c>option &lt;name&gt;: &lt;reason&gt;</c> and is a fixed text.
/// </summary>
internal static class ResumableUploadsOptionReader
{
    /// <summary>The most seconds an upload may lie untouched before it expires: seven days.</summary>
    public const int MaxLifetimeSeconds = 604800;

    /// <summary>The seconds an upload lasts when <c>--resumable-upload-lifetime</c> is not given: one hour.</summary>
    public const int DefaultLifetimeSeconds = 3600;

    /// <summary>The refusal of a lifetime that is not 1 to 604800 digits.</summary>
    public const string BadLifetime = "the lifetime must be 1 to 604800 seconds";

    /// <summary>The refusal of <c>--resumable-uploads</c> without <c>--allow-uploads</c>.</summary>
    public const string NeedsAllowUploads = "option resumable-uploads: needs --allow-uploads";

    /// <summary>The refusal of <c>--resumable-upload-lifetime</c> without <c>--resumable-uploads</c>.</summary>
    public const string LifetimeNeedsResumableUploads = "option resumable-upload-lifetime: needs --resumable-uploads";

    /// <summary><see cref="ReadLifetime"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<int> Lifetime = new(
        ReadLifetime,
        new("seconds", "1 to 604800, digits only"));

    /// <summary>Reads the seconds of <c>--resumable-upload-lifetime</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The seconds, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadLifetime(string argument, out int value)
    {
        var accepted = int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value is >= 1 and <= MaxLifetimeSeconds;
        value = accepted ? value : 0;

        return accepted ? null : BadLifetime;
    }

    /// <summary>Refuses <c>--resumable-uploads</c> without <c>--allow-uploads</c>, then a lifetime without <c>--resumable-uploads</c>.</summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine)
    {
        var reason = FindReason(commandLine);

        return reason is null ? null : new CommandLineFailure(SurlExitCode.FailedInit, reason, FollowedByTryHelpLine: true);
    }

    private static string? FindReason(SurlCommandLine commandLine)
    {
        if (!commandLine.ResumableUploads)
        {
            return commandLine.ResumableUploadLifetimeSeconds is null ? null : LifetimeNeedsResumableUploads;
        }

        return commandLine.AllowUploads ? null : NeedsAllowUploads;
    }
}
