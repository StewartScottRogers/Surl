using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads the Privacy Pass options (<c>--privacy-pass-issuer</c>, <c>--privacy-pass-issuer-path</c>, <c>--privacy-pass-issuer-name</c>,
/// <c>--privacy-pass-key</c>, <c>--privacy-pass-token-key</c>, <c>--privacy-pass-seed</c> and <c>--require-private-token</c>) and checks them
/// with each other by ADR-0224 decisions 2, 3 and 7. Every refusal is <see cref="SurlExitCode.FailedInit"/> and none echoes a key, a key file's
/// path or a seed: a reason is a fixed text.
/// </summary>
internal static class PrivacyPassOptionReader
{
    /// <summary>The long name of the repeatable option that names a path needing a token.</summary>
    public const string RequireLongName = "require-private-token";

    /// <summary>The path an issuer's directory is always served at (RFC 9578 section 4).</summary>
    public const string DirectoryPath = "/.well-known/private-token-issuer-directory";

    /// <summary>The path an issuer takes a <c>TokenRequest</c> at unless <c>--privacy-pass-issuer-path</c> gives another.</summary>
    public const string DefaultIssuerPath = "/privacy-pass/token-request";

    /// <summary>The most <c>--require-private-token</c> paths one run holds (ADR-0224 decision 2).</summary>
    public const int MaxRequiredPaths = 64;

    /// <summary>The longest path or issuer name accepted.</summary>
    public const int MaxLength = 256;

    /// <summary>A path that is not an absolute path with no query, fragment, space, backslash or <c>..</c> segment.</summary>
    public const string BadPath = "must be an absolute path of at most 256 printable characters, with no ?, #, space, backslash or .. segment";

    /// <summary>An issuer name that is not a server name.</summary>
    public const string BadIssuerName = "must be a server name: 1 to 256 letters, digits, dots, hyphens, underscores, colons or brackets";

    /// <summary>A <c>--require-private-token</c> past the limit.</summary>
    public const string TooManyPaths = "no more than 64 paths";

    /// <summary>A <c>--require-private-token</c> path that an earlier one covers or covers.</summary>
    public const string PathOverlaps = "the path overlaps an earlier --require-private-token path";

    /// <summary>A refusal text: <c>--privacy-pass-issuer-path</c> without the issuer.</summary>
    public const string IssuerPathNeedsIssuer = "(2) --privacy-pass-issuer-path: needs --privacy-pass-issuer";

    /// <summary>A refusal text: <c>--privacy-pass-key</c> without the issuer.</summary>
    public const string KeyNeedsIssuer = "(2) --privacy-pass-key: needs --privacy-pass-issuer";

    /// <summary>A refusal text: <c>--privacy-pass-issuer-name</c> with neither the issuer nor an origin path.</summary>
    public const string NameNeedsIssuerOrOrigin = "(2) --privacy-pass-issuer-name: needs --privacy-pass-issuer or --require-private-token";

    /// <summary>A refusal text: <c>--privacy-pass-seed</c> without the issuer.</summary>
    public const string SeedNeedsIssuer = "(2) --privacy-pass-seed: needs --privacy-pass-issuer";

    /// <summary>A refusal text: <c>--privacy-pass-key</c> together with <c>--privacy-pass-seed</c>.</summary>
    public const string KeyWithSeed = "(2) --privacy-pass-key: cannot be combined with --privacy-pass-seed";

    /// <summary>A refusal text: <c>--privacy-pass-token-key</c> together with <c>--privacy-pass-issuer</c>.</summary>
    public const string TokenKeyWithIssuer = "(2) --privacy-pass-token-key: cannot be combined with --privacy-pass-issuer";

    /// <summary>A refusal text: <c>--privacy-pass-token-key</c> with no origin path to guard.</summary>
    public const string TokenKeyNeedsOrigin = "(2) --privacy-pass-token-key: needs --require-private-token";

    /// <summary>A refusal text: origin paths with no key to trust.</summary>
    public const string RequireNeedsKeySource = "(2) --require-private-token: needs --privacy-pass-issuer or --privacy-pass-token-key";

    /// <summary>A refusal text: the issuer's request path is the directory's.</summary>
    public const string IssuerPathIsDirectory = "(2) --privacy-pass-issuer-path: cannot be the issuer directory's path";

    /// <summary>A refusal text: an origin path covers one of the issuer's two paths.</summary>
    public const string RequireOverlapsIssuer = "(2) --require-private-token: a path covers the issuer's directory or request path";

    /// <summary>A <c>--privacy-pass-type</c> that is not 1 or 2.</summary>
    public const string BadTokenType = "must be 1 (VOPRF, privately verifiable) or 2 (blind RSA, publicly verifiable)";

    /// <summary>A refusal text: <c>--privacy-pass-type 1</c> without the issuer, whose secret key alone checks a type 1 token.</summary>
    public const string TypeOneNeedsIssuer = "(2) --privacy-pass-type: type 1 needs --privacy-pass-issuer, since only the issuer's secret key checks a type 1 token";

    /// <summary>A refusal text: <c>--privacy-pass-token-key</c> with <c>--privacy-pass-type 1</c>.</summary>
    public const string TokenKeyWithTypeOne = "(2) --privacy-pass-token-key: cannot be combined with --privacy-pass-type 1";

    /// <summary>A refusal text: <c>--privacy-pass-type</c> with neither the issuer nor an origin path.</summary>
    public const string TypeNeedsIssuerOrOrigin = "(2) --privacy-pass-type: needs --privacy-pass-issuer or --require-private-token";

    /// <summary>A refusal text: <c>--privacy-pass-voprf-key</c> without <c>--privacy-pass-type 1</c>.</summary>
    public const string VoprfKeyNeedsTypeOne = "(2) --privacy-pass-voprf-key: needs --privacy-pass-type 1";

    /// <summary>A refusal text: <c>--privacy-pass-voprf-key</c> together with <c>--privacy-pass-seed</c>.</summary>
    public const string VoprfKeyWithSeed = "(2) --privacy-pass-voprf-key: cannot be combined with --privacy-pass-seed";

    /// <summary>A refusal text: <c>--privacy-pass-key</c> when type 2 is not among the types.</summary>
    public const string KeyNeedsTypeTwo = "(2) --privacy-pass-key: needs token type 2, which --privacy-pass-type leaves out";

    /// <summary><see cref="ReadTokenType"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<int> TokenType = new(
        ReadTokenType,
        new("type", "1 (VOPRF, privately verifiable) or 2 (blind RSA, publicly verifiable)"));

    /// <summary>Reads <c>--privacy-pass-type</c>: 1 or 2.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The type, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadTokenType(string argument, out int value)
    {
        value = argument switch
        {
            "1" => 1,
            "2" => 2,
            _ => 0,
        };

        return value == 0 ? BadTokenType : null;
    }

    /// <summary><see cref="ReadPath"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> Path = new(
        ReadPath,
        new("path", "an absolute path of at most 256 printable characters, with no ?, #, space, backslash or .. segment; one ending in / covers everything beneath it"));

    /// <summary><see cref="ReadIssuerName"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> IssuerName = new(
        ReadIssuerName,
        new("name", "a server name of 1 to 256 letters, digits, dots, hyphens, underscores, colons or brackets, with an optional port"));

    /// <summary>Reads a path for <c>--privacy-pass-issuer-path</c> or <c>--require-private-token</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The path, as given.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadPath(string argument, out string value)
    {
        value = argument;

        return IsPlainAbsolutePath(argument) ? null : BadPath;
    }

    /// <summary>Reads <c>--privacy-pass-issuer-name</c>: a name the challenge can carry as <c>issuer_name</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The name, as given.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadIssuerName(string argument, out string value)
    {
        value = argument;

        return argument.Length is >= 1 and <= MaxLength && argument.All(IsServerNameCharacter) ? null : BadIssuerName;
    }

    /// <summary>Finds why the newest <c>--require-private-token</c> is refused: past the limit, or overlapping an earlier path.</summary>
    /// <param name="paths">Every path read so far, in command-line order, the newest last.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? RefuseLatest(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count > MaxRequiredPaths)
        {
            return TooManyPaths;
        }

        var latest = paths[^1];

        return paths.Take(paths.Count - 1).Any(earlier => Covers(earlier, latest) || Covers(latest, earlier)) ? PathOverlaps : null;
    }

    /// <summary>
    /// Refuses, in this order: an issuer path, key or seed without <c>--privacy-pass-issuer</c>, a name with neither it nor an origin path, a key
    /// with a seed, a token key with the issuer or with no origin path, an origin path with no key to trust, an issuer request path that is the
    /// directory's, and an origin path that covers the issuer's directory or request path.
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
        var issuer = commandLine.PrivacyPassIssuer;
        var origin = commandLine.RequirePrivateTokenPaths.Count > 0;
        var typeReason = FindTypeReason(commandLine) ?? FindTypeKeyReason(commandLine);
        if (typeReason is not null)
        {
            return typeReason;
        }

        if (!issuer)
        {
            return FindReasonWithoutIssuer(commandLine, origin);
        }

        if (commandLine.PrivacyPassKeyFile is not null && commandLine.PrivacyPassSeed is not null)
        {
            return KeyWithSeed;
        }

        if (commandLine.PrivacyPassTokenKeyFile is not null)
        {
            return TokenKeyWithIssuer;
        }

        return FindPathReason(commandLine);
    }

    // What --privacy-pass-type refuses: type 1 needs the issuer (its secret key alone checks a type 1 token) and no token key.
    private static string? FindTypeReason(SurlCommandLine commandLine)
    {
        var typeOne = commandLine.PrivacyPassTypes.Contains(1);
        if (typeOne && commandLine.PrivacyPassTokenKeyFile is not null)
        {
            return TokenKeyWithTypeOne;
        }

        if (typeOne && !commandLine.PrivacyPassIssuer)
        {
            return TypeOneNeedsIssuer;
        }

        return commandLine.PrivacyPassTypes.Count > 0 && !commandLine.PrivacyPassIssuer && commandLine.RequirePrivateTokenPaths.Count == 0
            ? TypeNeedsIssuerOrOrigin
            : null;
    }

    // What the two issuer keys refuse: the type 1 key needs type 1 and no seed, the RSA key needs type 2 among the types.
    private static string? FindTypeKeyReason(SurlCommandLine commandLine)
    {
        if (commandLine.PrivacyPassVoprfKeyFile is not null)
        {
            return !commandLine.PrivacyPassTypes.Contains(1) ? VoprfKeyNeedsTypeOne
                : commandLine.PrivacyPassSeed is not null ? VoprfKeyWithSeed
                : null;
        }

        return commandLine.PrivacyPassKeyFile is not null && commandLine.PrivacyPassTypes.Count > 0 && !commandLine.PrivacyPassTypes.Contains(2)
            ? KeyNeedsTypeTwo
            : null;
    }

    private static string? FindReasonWithoutIssuer(SurlCommandLine commandLine, bool origin) =>
        commandLine.PrivacyPassIssuerPath is not null ? IssuerPathNeedsIssuer
        : commandLine.PrivacyPassKeyFile is not null ? KeyNeedsIssuer
        : commandLine.PrivacyPassSeed is not null ? SeedNeedsIssuer
        : commandLine.PrivacyPassIssuerName is not null && !origin ? NameNeedsIssuerOrOrigin
        : commandLine.PrivacyPassTokenKeyFile is not null && !origin ? TokenKeyNeedsOrigin
        : origin && commandLine.PrivacyPassTokenKeyFile is null ? RequireNeedsKeySource
        : null;

    private static string? FindPathReason(SurlCommandLine commandLine)
    {
        var requestPath = commandLine.PrivacyPassIssuerPath ?? DefaultIssuerPath;
        if (requestPath == DirectoryPath)
        {
            return IssuerPathIsDirectory;
        }

        return commandLine.RequirePrivateTokenPaths.Any(chosen => Covers(chosen, DirectoryPath) || Covers(chosen, requestPath))
            ? RequireOverlapsIssuer
            : null;
    }

    /// <summary>Whether a chosen path covers a request path: the same path, or a chosen folder (one ending in <c>/</c>) holding it.</summary>
    private static bool Covers(string chosen, string path) =>
        chosen.EndsWith('/') ? path.StartsWith(chosen, StringComparison.Ordinal) : path == chosen;

    private static bool IsPlainAbsolutePath(string path) =>
        path.Length is >= 1 and <= MaxLength
        && path[0] == '/'
        && path.All(character => character is > ' ' and < '\u007f')
        && path.IndexOfAny(['?', '#', '\\']) < 0
        && !path.Split('/').Contains("..", StringComparer.Ordinal);

    private static bool IsServerNameCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or ':' or '[' or ']' or '_';
}
