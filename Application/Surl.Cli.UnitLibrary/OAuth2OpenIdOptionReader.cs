using System.Globalization;
using System.Net;

namespace Surl.Cli;

/// <summary>
/// Reads the OpenID Connect options of ADR-0211 decision 4 and decision 8: <c>--oauth2-public-client</c>,
/// <c>--oauth2-redirect-uri</c>, <c>--oauth2-user</c>, <c>--oauth2-signing-key</c>, <c>--oauth2-issuer</c>,
/// <c>--oauth2-token-format</c>, <c>--oauth2-refresh-lifetime</c> and <c>--oauth2-seed</c>. Every refusal is exit 2
/// (<c>FailedInit</c>) and none holds an id, a URI, a claim value or a key: a reason is a fixed text.
/// </summary>
internal static class OAuth2OpenIdOptionReader
{
    /// <summary>The most redirect URIs one client holds.</summary>
    public const int MaxRedirectUrisPerClient = 16;

    /// <summary>The most <c>--oauth2-user</c> options one run holds.</summary>
    public const int MaxUsers = 64;

    /// <summary>A public client id that is empty, over 128 characters, holds <c>:</c> or a character outside printable ASCII.</summary>
    public const string BadPublicClientId = "the client id must be 1 to 128 printable characters and hold no colon";

    /// <summary>A <c>--oauth2-redirect-uri</c> with no <c>=</c>.</summary>
    public const string NeedsIdEqualsUri = "needs <client id>=<redirect URI>";

    /// <summary>A redirect URI the provider refuses to register.</summary>
    public const string BadRedirectUri =
        "the redirect URI must be absolute, https or http to a loopback address, with no fragment or wildcard, in 512 characters or fewer";

    /// <summary>A seventeenth redirect URI for one client.</summary>
    public const string TooManyRedirectUris = "no more than 16 redirect URIs for one client";

    /// <summary>A redirect URI naming a client that is not given.</summary>
    public const string RedirectUriNamesNoClient = "(2) --oauth2-redirect-uri names a client that --oauth2-client and --oauth2-public-client do not give";

    /// <summary>A <c>--oauth2-user</c> with no account or a claim not of the form <c>name=value</c>.</summary>
    public const string BadUser = "needs <account>[;<claim>=<value>]... with a non-empty account";

    /// <summary>A <c>--oauth2-user</c> claim outside the OpenID Connect Core section 5.1 list, or <c>sub</c>.</summary>
    public const string UnknownClaim =
        "the claims are name, given_name, family_name, preferred_username, email, email_verified and locale; sub is the account name";

    /// <summary>A claim value over 256 characters, or <c>email_verified</c> that is not <c>true</c> or <c>false</c>.</summary>
    public const string BadClaimValue = "a claim value is at most 256 characters, and email_verified is true or false";

    /// <summary>A claim given twice for one user.</summary>
    public const string DuplicateClaim = "a claim is given once for each user";

    /// <summary>A second <c>--oauth2-user</c> for one account.</summary>
    public const string DuplicateUser = "a user of that account is already given";

    /// <summary>A 65th <c>--oauth2-user</c>.</summary>
    public const string TooManyUsers = "no more than 64 users";

    /// <summary>An issuer that is not a usable URL.</summary>
    public const string BadIssuer =
        "the issuer must be an absolute https (or http) URL with no query, fragment or trailing slash, in 256 characters or fewer";

    /// <summary>A token format other than <c>opaque</c> or <c>jwt</c>.</summary>
    public const string BadTokenFormat = "the token format is opaque or jwt";

    /// <summary>A refresh lifetime that is not a whole number of seconds from 1 to 31536000.</summary>
    public const string BadRefreshLifetime = "the refresh lifetime must be 1 to 31536000 seconds";

    /// <summary>A seed that is not an integer.</summary>
    public const string BadSeed = "the seed must be an integer";

    /// <summary>An <c>http</c> issuer without <c>--oauth2-allow-http</c>.</summary>
    public const string NeedsAllowHttpForHttpIssuer = "(2) an http --oauth2-issuer needs --oauth2-allow-http";

    private const int MaxIdLength = 128;
    private const int MaxRedirectUriLength = 512;
    private const int MaxClaimValueLength = 256;
    private const int MaxIssuerLength = 256;

    private static readonly string[] ClaimNames =
        ["name", "given_name", "family_name", "preferred_username", "email", "email_verified", "locale"];

    /// <summary><see cref="ReadPublicClient"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<string> PublicClient = new(
        ReadPublicClient,
        new("id", "a client id of 1 to 128 printable ASCII characters with no colon"));

    /// <summary><see cref="ReadRedirectUri"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<OAuth2RedirectUri> RedirectUri = new(
        ReadRedirectUri,
        new("id=uri", "a client id, an equals sign and an absolute https URI, or http to a loopback address, with no fragment"));

    /// <summary><see cref="ReadUser"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<OAuth2UserDefinition> User = new(
        ReadUser,
        new("account[;claim=value]...", "an account name, then claims of name, given_name, family_name, preferred_username, email, email_verified or locale, each after a semicolon"));

    /// <summary><see cref="ReadIssuer"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<string> Issuer = new(
        ReadIssuer,
        new("url", "an absolute https URL (http with --oauth2-allow-http) of at most 256 characters, with no query, fragment or trailing slash"));

    /// <summary><see cref="ReadTokenFormat"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<OAuth2TokenFormat> TokenFormat = new(
        ReadTokenFormat,
        new("word", "opaque or jwt, in any case"));

    /// <summary><see cref="ReadRefreshLifetime"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<int> RefreshLifetime = new(
        ReadRefreshLifetime,
        new("seconds", "1 to 31536000, digits only"));

    /// <summary><see cref="ReadSeed"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<long> Seed = new(
        ReadSeed,
        new("n", "a whole number, negative allowed"));

    /// <summary>Every option that only makes sense with a client, for the "needs a client" refusal.</summary>
    public static readonly string[] OptionsThatNeedAClient =
    [
        "oauth2-token-path", "oauth2-token-lifetime", "oauth2-redirect-uri", "oauth2-user", "oauth2-signing-key", "oauth2-issuer",
        "oauth2-token-format", "oauth2-refresh-lifetime", "oauth2-allow-plain-pkce", "oauth2-seed",
    ];

    /// <summary>The long names of the options whose giving turns the OpenID Connect endpoints on (ADR-0211 decision 4).</summary>
    public static readonly string[] OpenIdConnectOptions =
    [
        "oauth2-public-client", "oauth2-redirect-uri", "oauth2-user", "oauth2-signing-key", "oauth2-issuer", "oauth2-token-format",
        "oauth2-refresh-lifetime", "oauth2-allow-plain-pkce", "oauth2-seed",
    ];

    /// <summary>Whether an option is one whose count or repeats <see cref="RefuseLatest"/> checks as each is read.</summary>
    /// <param name="longName">The option's long name.</param>
    /// <returns><see langword="true"/> for the client, public client, redirect URI and user options.</returns>
    public static bool IsCountedAcrossTheLine(string longName) =>
        longName is "oauth2-client" or "oauth2-public-client" or "oauth2-redirect-uri" or "oauth2-user";

    /// <summary>Reads <c>--oauth2-public-client</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The id, when accepted; an empty string otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadPublicClient(string argument, out string value)
    {
        var accepted = argument.Length is >= 1 and <= MaxIdLength && argument.All(character => character is >= ' ' and <= '~' and not ':');
        value = accepted ? argument : string.Empty;

        return accepted ? null : BadPublicClientId;
    }

    /// <summary>Reads <c>--oauth2-redirect-uri</c>, split at its first <c>=</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The registration, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadRedirectUri(string argument, out OAuth2RedirectUri value)
    {
        value = new(string.Empty, string.Empty);
        var equals = argument.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0)
        {
            return NeedsIdEqualsUri;
        }

        var id = argument[..equals];
        var uri = argument[(equals + 1)..];
        if (ReadPublicClient(id, out _) is not null)
        {
            return OAuth2OptionReader.BadId;
        }

        if (!IsAcceptableRedirectUri(uri))
        {
            return BadRedirectUri;
        }

        value = new(id, uri);

        return null;
    }

    /// <summary>Reads <c>--oauth2-user</c>: an account, then <c>;claim=value</c> items.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The user, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadUser(string argument, out OAuth2UserDefinition value)
    {
        value = new(string.Empty, new Dictionary<string, string>());
        var parts = argument.Split(';');
        if (parts[0].Length == 0 || parts[0].Any(char.IsControl))
        {
            return BadUser;
        }

        var claims = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in parts.Skip(1))
        {
            if (ReadClaim(part, claims) is { } reason)
            {
                return reason;
            }
        }

        value = new(parts[0], claims);

        return null;
    }

    /// <summary>Reads <c>--oauth2-issuer</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The issuer, when accepted; an empty string otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadIssuer(string argument, out string value)
    {
        var accepted = argument.Length <= MaxIssuerLength
            && !argument.EndsWith('/')
            && !argument.Any(character => character is <= ' ' or > '~' or '?' or '#')
            && Uri.TryCreate(argument, UriKind.Absolute, out var uri)
            && uri.Scheme is "https" or "http"
            && uri.Host.Length > 0;
        value = accepted ? argument : string.Empty;

        return accepted ? null : BadIssuer;
    }

    /// <summary>Reads <c>--oauth2-token-format</c>: <c>opaque</c> or <c>jwt</c>, in any case.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The format, when accepted; <see cref="OAuth2TokenFormat.Opaque"/> otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadTokenFormat(string argument, out OAuth2TokenFormat value)
    {
        value = OAuth2TokenFormat.Opaque;
        if (string.Equals(argument, "opaque", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        value = OAuth2TokenFormat.Jwt;

        return string.Equals(argument, "jwt", StringComparison.OrdinalIgnoreCase) ? null : BadTokenFormat;
    }

    /// <summary>Reads <c>--oauth2-refresh-lifetime</c>: digits only, 1 to 31536000.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The lifetime in seconds, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadRefreshLifetime(string argument, out int value)
    {
        var accepted = int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value is >= 1 and <= OAuth2OptionReader.MaxTokenLifetimeSeconds;
        value = accepted ? value : 0;

        return accepted ? null : BadRefreshLifetime;
    }

    /// <summary>Reads <c>--oauth2-seed</c>: a whole number, a leading sign allowed.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The seed, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadSeed(string argument, out long value)
    {
        var accepted = long.TryParse(argument, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

        return accepted ? null : BadSeed;
    }

    /// <summary>
    /// Refuses the option just read when it goes past a limit or repeats what an earlier one gave: a client id (secret or
    /// public) once, 64 clients in all, 16 redirect URIs for one client, a user account once, 64 users.
    /// </summary>
    /// <param name="commandLine">The command line read so far; the newest value of the option is last in its list.</param>
    /// <param name="longName">The long name of the option just read.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? RefuseLatest(SurlCommandLine commandLine, string longName) => longName switch
    {
        "oauth2-client" => RefuseLatestClient(commandLine, commandLine.OAuth2Clients[^1].Id),
        "oauth2-public-client" => RefuseLatestClient(commandLine, commandLine.OAuth2PublicClients[^1]),
        "oauth2-redirect-uri" => RefuseLatestRedirectUri(commandLine),
        _ => RefuseLatestUser(commandLine),
    };

    /// <summary>
    /// Refuses an OpenID Connect option that cannot work: a redirect URI naming a client that is not given, then an
    /// <c>http</c> issuer without <c>--oauth2-allow-http</c>.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine)
    {
        var ids = ClientIds(commandLine);
        if (commandLine.OAuth2RedirectUris.Any(redirect => !ids.Contains(redirect.ClientId)))
        {
            return new CommandLineFailure(Surl.Protocol.Abstractions.SurlExitCode.FailedInit, RedirectUriNamesNoClient);
        }

        return commandLine.OAuth2Issuer is { } issuer && issuer.StartsWith("http:", StringComparison.OrdinalIgnoreCase) && !commandLine.OAuth2AllowHttp
            ? new CommandLineFailure(Surl.Protocol.Abstractions.SurlExitCode.FailedInit, NeedsAllowHttpForHttpIssuer)
            : null;
    }

    /// <summary>The ids of every client given, secret ones then public ones.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <returns>The ids, compared ordinally.</returns>
    public static HashSet<string> ClientIds(SurlCommandLine commandLine) =>
        new([.. commandLine.OAuth2Clients.Select(client => client.Id), .. commandLine.OAuth2PublicClients], StringComparer.Ordinal);

    private static string? RefuseLatestClient(SurlCommandLine commandLine, string latestId)
    {
        var all = new List<string>([.. commandLine.OAuth2Clients.Select(client => client.Id), .. commandLine.OAuth2PublicClients]);
        if (all.Count > OAuth2OptionReader.MaxClients)
        {
            return OAuth2OptionReader.TooManyClients;
        }

        return all.Count(id => string.Equals(id, latestId, StringComparison.Ordinal)) > 1 ? OAuth2OptionReader.DuplicateId : null;
    }

    private static string? RefuseLatestRedirectUri(SurlCommandLine commandLine)
    {
        var latest = commandLine.OAuth2RedirectUris[^1];

        return commandLine.OAuth2RedirectUris.Count(redirect => string.Equals(redirect.ClientId, latest.ClientId, StringComparison.Ordinal))
            > MaxRedirectUrisPerClient
            ? TooManyRedirectUris
            : null;
    }

    private static string? RefuseLatestUser(SurlCommandLine commandLine)
    {
        if (commandLine.OAuth2Users.Count > MaxUsers)
        {
            return TooManyUsers;
        }

        var latest = commandLine.OAuth2Users[^1];

        return commandLine.OAuth2Users.Count(user => string.Equals(user.Account, latest.Account, StringComparison.Ordinal)) > 1
            ? DuplicateUser
            : null;
    }

    private static string? ReadClaim(string part, Dictionary<string, string> claims)
    {
        var equals = part.IndexOf('=', StringComparison.Ordinal);
        if (equals < 1)
        {
            return BadUser;
        }

        var name = part[..equals];
        var claimValue = part[(equals + 1)..];
        if (!ClaimNames.Contains(name, StringComparer.Ordinal))
        {
            return UnknownClaim;
        }

        if (claimValue.Length > MaxClaimValueLength || (name == "email_verified" && claimValue is not ("true" or "false")))
        {
            return BadClaimValue;
        }

        return claims.TryAdd(name, claimValue) ? null : DuplicateClaim;
    }

    private static bool IsAcceptableRedirectUri(string text)
    {
        if (text.Length > MaxRedirectUriLength
            || text.Any(character => character is <= ' ' or > '~' or '*' or '#')
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme == "https" || (uri.Scheme == "http" && IsLoopbackHost(uri.Host));
    }

    private static bool IsLoopbackHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));
}
