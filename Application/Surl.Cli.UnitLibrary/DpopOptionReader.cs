using System.Globalization;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads the DPoP options (<c>--dpop-required</c>, <c>--dpop-bind</c>, <c>--dpop-nonce</c>, <c>--dpop-nonce-lifetime</c>,
/// <c>--dpop-iat-window</c>, <c>--dpop-alg</c> and <c>--dpop-seed</c>) and checks them with each other and the rest of the line by ADR-0223
/// decision 2. A refusal is <see cref="SurlExitCode.FailedInit"/>, names the option and holds no token, thumbprint or seed: its reason is a fixed text.
/// </summary>
internal static class DpopOptionReader
{
    /// <summary>The long name of the repeatable option that names a key thumbprint.</summary>
    public const string BindLongName = "dpop-bind";

    /// <summary>The most <c>--dpop-bind</c> thumbprints one run holds (ADR-0223 decision 2).</summary>
    public const int MaxBindThumbprints = 16;

    /// <summary>The length of an unpadded base64url SHA-256, which is what an RFC 7638 thumbprint is.</summary>
    public const int ThumbprintLength = 43;

    /// <summary>The longest <c>--dpop-nonce-lifetime</c> in seconds: one day.</summary>
    public const int MaxNonceLifetimeSeconds = 86400;

    /// <summary>The longest <c>--dpop-iat-window</c> in seconds: one hour.</summary>
    public const int MaxIatWindowSeconds = 3600;

    /// <summary>The refusal when nothing configured gives the server a token to bind.</summary>
    public const string NeedsAToken =
        "(2) --dpop-required: needs a token to take: a --user :<token> account, --user-file, or an OAuth 2.0 client (--oauth2-client or --oauth2-public-client)";

    /// <summary>The refusal of a <c>--dpop-bind</c> that is not 43 characters of base64url.</summary>
    public const string BadThumbprint = "must be a key thumbprint: 43 characters of base64url (an unpadded SHA-256, RFC 7638)";

    /// <summary>The refusal of a <c>--dpop-bind</c> past the limit.</summary>
    public const string TooManyThumbprints = "no more than 16 thumbprints";

    /// <summary>The refusal of a <c>--dpop-nonce-lifetime</c> outside 1 to 86400.</summary>
    public const string BadNonceLifetime = "the lifetime must be 1 to 86400 seconds";

    /// <summary>The refusal of a <c>--dpop-iat-window</c> outside 1 to 3600.</summary>
    public const string BadIatWindow = "the window must be 1 to 3600 seconds";

    /// <summary>The refusal of a <c>--dpop-alg</c> that is not <c>ES256</c>, <c>PS256</c> or <c>RS256</c>.</summary>
    public const string BadAlgorithm = "the name must be ES256, PS256 or RS256";

    /// <summary><see cref="ReadThumbprint"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> Thumbprint = new(
        ReadThumbprint,
        new("thumbprint", "43 characters of base64url: an unpadded SHA-256 thumbprint of a JWK (RFC 7638)"));

    /// <summary><see cref="ReadNonceLifetime"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<int> NonceLifetime = new(
        ReadNonceLifetime,
        new("seconds", "1 to 86400, digits only"));

    /// <summary><see cref="ReadIatWindow"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<int> IatWindow = new(
        ReadIatWindow,
        new("seconds", "1 to 3600, digits only"));

    /// <summary><see cref="ReadAlgorithm"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> Algorithm = new(
        ReadAlgorithm,
        new("algorithm", "ES256, PS256 or RS256, upper case"));

    /// <summary>Reads a <c>--dpop-bind</c> thumbprint.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The thumbprint as given, when accepted; empty otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadThumbprint(string argument, out string value)
    {
        var accepted = argument.Length == ThumbprintLength && argument.All(IsBase64UrlCharacter);
        value = accepted ? argument : string.Empty;

        return accepted ? null : BadThumbprint;
    }

    /// <summary>Reads the seconds of <c>--dpop-nonce-lifetime</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The seconds, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadNonceLifetime(string argument, out int value) => ReadSeconds(argument, MaxNonceLifetimeSeconds, BadNonceLifetime, out value);

    /// <summary>Reads the seconds of <c>--dpop-iat-window</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The seconds, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadIatWindow(string argument, out int value) => ReadSeconds(argument, MaxIatWindowSeconds, BadIatWindow, out value);

    /// <summary>Reads a <c>--dpop-alg</c> name, compared ordinally, so <c>none</c>, <c>HS256</c>, <c>EdDSA</c> and any other spelling are refused.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The name, when accepted; empty otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadAlgorithm(string argument, out string value)
    {
        var accepted = argument is "ES256" or "PS256" or "RS256";
        value = accepted ? argument : string.Empty;

        return accepted ? null : BadAlgorithm;
    }

    /// <summary>Finds why the newest <c>--dpop-bind</c> is refused: past the limit of 16 thumbprints.</summary>
    /// <param name="thumbprints">Every thumbprint read so far, the newest last.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? RefuseLatest(IReadOnlyList<string> thumbprints)
    {
        ArgumentNullException.ThrowIfNull(thumbprints);

        return thumbprints.Count > MaxBindThumbprints ? TooManyThumbprints : null;
    }

    /// <summary>
    /// Refuses, in this order: an option that needs <c>--dpop-required</c> (<c>--dpop-bind</c>, <c>--dpop-nonce</c>, <c>--dpop-iat-window</c> and
    /// <c>--dpop-alg</c> without it), <c>--dpop-required</c> when the line configures no token (no <c>--user</c> with an empty name, no
    /// <c>--user-file</c>, which may hold one, and no OAuth 2.0 client), then <c>--dpop-nonce-lifetime</c> or <c>--dpop-seed</c> without <c>--dpop-nonce</c>.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine)
    {
        var reason = FindReason(commandLine);

        return reason is null ? null : new CommandLineFailure(SurlExitCode.FailedInit, reason);
    }

    private static string? FindReason(SurlCommandLine commandLine)
    {
        if (!commandLine.DpopRequired)
        {
            return FindOptionNeedingTheRequirement(commandLine);
        }

        if (!ConfiguresAToken(commandLine))
        {
            return NeedsAToken;
        }

        return commandLine.DpopNonce ? null : FindOptionNeedingNonces(commandLine);
    }

    private static string? FindOptionNeedingTheRequirement(SurlCommandLine commandLine)
    {
        if (commandLine.DpopBind.Count > 0)
        {
            return Needs("--dpop-bind", "--dpop-required");
        }

        if (commandLine.DpopNonce)
        {
            return Needs("--dpop-nonce", "--dpop-required");
        }

        if (commandLine.DpopIatWindowSeconds is not null)
        {
            return Needs("--dpop-iat-window", "--dpop-required");
        }

        return commandLine.DpopAlgorithms.Count > 0 ? Needs("--dpop-alg", "--dpop-required") : FindOptionNeedingNonces(commandLine);
    }

    private static string? FindOptionNeedingNonces(SurlCommandLine commandLine)
    {
        if (commandLine.DpopNonceLifetimeSeconds is not null)
        {
            return Needs("--dpop-nonce-lifetime", "--dpop-nonce");
        }

        return commandLine.DpopSeed is not null ? Needs("--dpop-seed", "--dpop-nonce") : null;
    }

    private static string Needs(string option, string partner) => $"(2) {option}: needs {partner}";

    private static string? ReadSeconds(string argument, int most, string refusal, out int value)
    {
        var accepted = int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 1 && value <= most;
        value = accepted ? value : 0;

        return accepted ? null : refusal;
    }

    private static bool IsBase64UrlCharacter(char character) =>
        character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_';

    private static bool ConfiguresAToken(SurlCommandLine commandLine) =>
        commandLine.Accounts.Any(account => account.UserName.Length == 0)
        || commandLine.UserFile is not null
        || commandLine.OAuth2Clients.Count > 0
        || commandLine.OAuth2PublicClients.Count > 0;
}
