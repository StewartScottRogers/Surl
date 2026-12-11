using System.Globalization;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads <c>--oauth2-client</c>, <c>--oauth2-token-path</c> and <c>--oauth2-token-lifetime</c> by ADR-0211 decision 3 and
/// checks them with <c>--oauth2-allow-http</c> and the listen URLs. Every refusal is <see cref="SurlExitCode.FailedInit"/>
/// and none names a secret, an id or a path: a reason is a fixed text.
/// </summary>
internal static class OAuth2OptionReader
{
    /// <summary>The most <c>--oauth2-client</c> options one run holds (ADR-0211 decision 3).</summary>
    public const int MaxClients = 64;

    /// <summary>The token path unless <c>--oauth2-token-path</c> gives another.</summary>
    public const string DefaultTokenPath = "/oauth2/token";

    /// <summary>The token lifetime in seconds unless <c>--oauth2-token-lifetime</c> gives another.</summary>
    public const int DefaultTokenLifetimeSeconds = 3600;

    /// <summary>The longest token lifetime, one year, in seconds.</summary>
    public const int MaxTokenLifetimeSeconds = 31_536_000;

    /// <summary>A <c>--oauth2-client</c> with no <c>:</c>.</summary>
    public const string NeedsIdColonSecret = "needs <id>:<secret>";

    /// <summary>A client id that is empty, over 128 characters, or holds a character outside printable ASCII.</summary>
    public const string BadId = "the client id must be 1 to 128 printable characters";

    /// <summary>A client secret that is empty, over 256 characters, or holds a character outside printable ASCII.</summary>
    public const string BadSecret = "the client secret must be 1 to 256 printable characters";

    /// <summary>A second client of one id.</summary>
    public const string DuplicateId = "a client of that id is already given";

    /// <summary>A <c>--oauth2-client</c> past <see cref="MaxClients"/>.</summary>
    public const string TooManyClients = "no more than 64 clients";

    /// <summary>A token path that is not a path this provider can claim.</summary>
    public const string BadTokenPath = "the token path must start with / and be 2 to 256 characters, with no ?, # or .. segment";

    /// <summary>A lifetime that is not a whole number of seconds from 1 to 31536000.</summary>
    public const string BadLifetime = "the token lifetime must be 1 to 31536000 seconds";

    /// <summary><c>--oauth2-token-path</c>, <c>--oauth2-token-lifetime</c> or <c>--oauth2-allow-http</c> with no client.</summary>
    public const string NeedsAClient = "(2) the --oauth2-* options need an --oauth2-client";

    /// <summary>A provider on a plain <c>http</c> listen URL, without <c>--oauth2-allow-http</c>.</summary>
    public const string NeedsSecureListener =
        "(2) --oauth2-client needs an https listen URL; a plain http one needs --oauth2-allow-http";

    private const int MaxIdLength = 128;
    private const int MaxSecretLength = 256;
    private const int MaxPathLength = 256;

    /// <summary><see cref="ReadClient"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<OAuth2ClientCredential> Client = new(
        ReadClient,
        new("id:secret", "a client id of 1 to 128 printable ASCII characters, a colon and a secret of 1 to 256, split at the first colon"));

    /// <summary><see cref="ReadTokenPath"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<string> TokenPath = new(
        ReadTokenPath,
        new("path", "2 to 256 printable ASCII characters starting with /, with no ?, # or .. segment"));

    /// <summary><see cref="ReadTokenLifetime"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<int> TokenLifetime = new(
        ReadTokenLifetime,
        new("seconds", "1 to 31536000, digits only"));

    /// <summary>Reads one <c>--oauth2-client</c> argument, split at its first <c>:</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The client, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadClient(string argument, out OAuth2ClientCredential value)
    {
        value = new(string.Empty, string.Empty);
        var colon = argument.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            return NeedsIdColonSecret;
        }

        var id = argument[..colon];
        var secret = argument[(colon + 1)..];
        if (!IsPrintable(id, MaxIdLength))
        {
            return BadId;
        }

        if (!IsPrintable(secret, MaxSecretLength))
        {
            return BadSecret;
        }

        value = new(id, secret);
        return null;
    }

    /// <summary>Reads <c>--oauth2-token-path</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The path, when accepted; an empty string otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadTokenPath(string argument, out string value)
    {
        var accepted = argument.Length is >= 2 and <= MaxPathLength
            && argument[0] == '/'
            && argument.All(character => character is > ' ' and <= '~' && character is not ('?' or '#'))
            && !argument.Split('/').Contains("..");
        value = accepted ? argument : string.Empty;
        return accepted ? null : BadTokenPath;
    }

    /// <summary>Reads <c>--oauth2-token-lifetime</c>: digits only, 1 to <see cref="MaxTokenLifetimeSeconds"/>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The lifetime in seconds, when accepted; 0 otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? ReadTokenLifetime(string argument, out int value)
    {
        var accepted = int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value is >= 1 and <= MaxTokenLifetimeSeconds;
        value = accepted ? value : 0;
        return accepted ? null : BadLifetime;
    }

    /// <summary>
    /// Refuses the client just added when its id repeats an earlier one, then one past <see cref="MaxClients"/>.
    /// </summary>
    /// <param name="clients">Every client read so far, the newest last.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? RefuseLatest(IReadOnlyList<OAuth2ClientCredential> clients)
    {
        if (clients.Count > MaxClients)
        {
            return TooManyClients;
        }

        var latest = clients[^1];
        return clients.Take(clients.Count - 1).Any(client => string.Equals(client.Id, latest.Id, StringComparison.Ordinal))
            ? DuplicateId
            : null;
    }

    /// <summary>
    /// Refuses a provider option given without a client, then a client on a plain <c>http</c> listen URL without
    /// <c>--oauth2-allow-http</c>.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <param name="givenOptions">The long names of every option given.</param>
    /// <param name="listenUrls">Every listen URL the line serves.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(
        SurlCommandLine commandLine, IReadOnlySet<string> givenOptions, IReadOnlyList<ListenUrl> listenUrls)
    {
        if (commandLine.OAuth2Clients.Count == 0)
        {
            return commandLine.OAuth2AllowHttp || givenOptions.Overlaps(["oauth2-token-path", "oauth2-token-lifetime"])
                ? new CommandLineFailure(SurlExitCode.FailedInit, NeedsAClient)
                : null;
        }

        return !commandLine.OAuth2AllowHttp && listenUrls.Any(listenUrl => listenUrl.Scheme == "http")
            ? new CommandLineFailure(SurlExitCode.FailedInit, NeedsSecureListener)
            : null;
    }

    private static bool IsPrintable(string text, int maxLength) =>
        text.Length >= 1 && text.Length <= maxLength && text.All(character => character is >= ' ' and <= '~');
}
