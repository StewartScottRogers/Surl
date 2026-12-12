using System.Globalization;
using System.Text;

namespace Surl.Api;

/// <summary>
/// Spells the OpenID Connect members of <see cref="SurlServerOptions"/> as <c>surl</c>'s own options (ADR-0211 decisions 4
/// and 7, BL-2638) and refuses the misuse the options' grammar cannot spell. No text built here holds a secret, a claim value
/// or a key: a refusal names the property, never the item.
/// </summary>
internal static class OAuth2OpenIdArguments
{
    /// <summary>
    /// The path <c>--oauth2-signing-key</c> is given when <see cref="SurlServerOptions.OAuth2SigningKey"/> holds PEM text, and
    /// the only path <see cref="ReadStartFileWithSigningKey"/> answers from memory.
    /// </summary>
    public const string SigningKeyPath = "surl-api-oauth2-signing-key.pem";

    /// <summary>Appends each OpenID Connect option the options' members differ from the default for.</summary>
    /// <param name="arguments">The words so far.</param>
    /// <param name="options">The options.</param>
    public static void Add(List<string> arguments, SurlServerOptions options)
    {
        foreach (var id in options.OAuth2PublicClients)
        {
            arguments.AddRange(["--oauth2-public-client", id]);
        }

        foreach (var redirect in options.OAuth2RedirectUris)
        {
            arguments.AddRange(["--oauth2-redirect-uri", redirect.ClientId + "=" + redirect.Uri]);
        }

        foreach (var user in options.OAuth2Users)
        {
            arguments.AddRange(["--oauth2-user", UserText(user)]);
        }

        AddSettings(arguments, options);
    }

    /// <summary>Refuses a null item, a null or empty field and any text the options' grammar would misread.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">An OpenID Connect member is misused.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        if (options.OAuth2PublicClients.Any(id => id is null || id.Contains(':')))
        {
            throw new ArgumentException("OAuth2PublicClients may not hold null or an id with ':'.", nameof(options));
        }

        ThrowIfRedirectUrisOrUsersMisused(options);
        if (options.OAuth2SigningKey is { } pem && string.IsNullOrWhiteSpace(pem))
        {
            throw new ArgumentException("OAuth2SigningKey may not be empty.", nameof(options));
        }

        if (options.OAuth2RefreshLifetime is { } lifetime && lifetime.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            throw new ArgumentException("OAuth2RefreshLifetime must be a whole number of seconds.", nameof(options));
        }
    }

    /// <summary>
    /// Answers <see cref="SigningKeyPath"/> with the options' PEM text and every other path through <paramref name="readFile"/>
    /// (the disk when it is null); without a PEM it returns <paramref name="readFile"/> untouched.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="readFile">The host's start-file reader, or null for the disk.</param>
    /// <returns>The reader a start reads its files through.</returns>
    public static Func<string, byte[]>? ReadStartFileWithSigningKey(SurlServerOptions options, Func<string, byte[]>? readFile)
    {
        if (options.OAuth2SigningKey is not { } pem)
        {
            return readFile;
        }

        var key = Encoding.UTF8.GetBytes(pem);

        return path => string.Equals(path, SigningKeyPath, StringComparison.Ordinal) ? key : (readFile ?? File.ReadAllBytes)(path);
    }

    private static void ThrowIfRedirectUrisOrUsersMisused(SurlServerOptions options)
    {
        if (options.OAuth2RedirectUris.Any(redirect => redirect?.ClientId is null || redirect.Uri is null || redirect.ClientId.Contains('=')))
        {
            throw new ArgumentException("OAuth2RedirectUris may not hold null, a null id or URI, or an id with '='.", nameof(options));
        }

        if (options.OAuth2Users.Any(user => !IsSpellable(user)))
        {
            throw new ArgumentException(
                "OAuth2Users may not hold null, a null or empty account, or a claim with a null value, a name with '=' or ';', or a value with ';'.",
                nameof(options));
        }
    }

    private static void AddSettings(List<string> arguments, SurlServerOptions options)
    {
        if (options.OAuth2SigningKey is not null)
        {
            arguments.AddRange(["--oauth2-signing-key", SigningKeyPath]);
        }

        if (options.OAuth2Issuer is { } issuer)
        {
            arguments.AddRange(["--oauth2-issuer", issuer]);
        }

        if (options.OAuth2TokenFormat is { } format)
        {
            arguments.AddRange(["--oauth2-token-format", format == SurlOAuth2TokenFormat.Jwt ? "jwt" : "opaque"]);
        }

        if (options.OAuth2RefreshLifetime is { } lifetime)
        {
            arguments.AddRange(["--oauth2-refresh-lifetime", (lifetime.Ticks / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture)]);
        }

        if (options.OAuth2AllowPlainPkce)
        {
            arguments.Add("--oauth2-allow-plain-pkce");
        }

        if (options.OAuth2Seed is { } seed)
        {
            arguments.AddRange(["--oauth2-seed", seed.ToString(CultureInfo.InvariantCulture)]);
        }
    }

    private static string UserText(SurlOAuth2User user) =>
        string.Concat(user.Account, string.Concat((user.Claims ?? new Dictionary<string, string>()).Select(claim => $";{claim.Key}={claim.Value}")));

    private static bool IsSpellable(SurlOAuth2User? user) =>
        user is { Account: { Length: > 0 } account }
        && !account.Contains(';')
        && (user.Claims ?? new Dictionary<string, string>()).All(claim =>
            claim.Value is not null && !claim.Key.Contains('=') && !claim.Key.Contains(';') && !claim.Value.Contains(';'));
}
