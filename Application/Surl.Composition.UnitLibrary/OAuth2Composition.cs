using Surl.Authentication;
using Surl.Cli;
using Surl.OpenIdProvider;
using Surl.Output;
using Surl.Protocol.Abstractions;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition;

/// <summary>
/// Composes the OAuth 2.0 and OpenID Connect options (ADR-0211 decisions 3, 4 and 8): the instance's one OpenID provider,
/// which the HTTP/1.x, HTTP/2 and HTTP/3 servers share, the signing key file and users checked before the lock, and the
/// start warnings of the loosening options. Without a client there is no provider; without an OpenID Connect option the
/// provider serves only the token endpoint's client credentials grant, as it did before those options existed.
/// </summary>
internal static class OAuth2Composition
{
    /// <summary>
    /// Reads <c>--oauth2-signing-key</c> and checks every <c>--oauth2-user</c> against the accounts, both before the
    /// data-directory lock is taken.
    /// </summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="readFile">The start-file seam the other start files are read through.</param>
    /// <param name="accountNames">Every configured account's user name.</param>
    /// <returns>The key (<see langword="null"/> without the option, or on failure), or the failure's exit code and message after <c>surl: </c>.</returns>
    internal static (OAuth2SigningKey? Key, SurlExitCode ExitCode, string? FailureMessage) ReadStartInputs(
        SurlCommandLine commandLine, Func<string, byte[]> readFile, IReadOnlyList<string> accountNames)
    {
        if (commandLine.OAuth2Users.FirstOrDefault(user => !accountNames.Contains(user.Account, StringComparer.Ordinal)) is { } unknown)
        {
            return (null, SurlExitCode.FailedInit, $"(2) --oauth2-user: there is no account named {unknown.Account}");
        }

        return commandLine.OAuth2SigningKeyFile is { } path ? ReadSigningKey(path, readFile) : (null, SurlExitCode.Ok, null);
    }

    /// <summary>
    /// Makes the provider: the clients with only the hash of each secret kept, their redirect URIs, one token book on the
    /// injected clock, the client credentials endpoint at the chosen path and lifetime, and, once an OpenID Connect option
    /// is given, the authorization code grant, ID tokens, refresh tokens and the discovery documents.
    /// </summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="timeProvider">The clock every token expiry comes from.</param>
    /// <param name="signingKey">The key <see cref="ReadStartInputs"/> read, or <see langword="null"/> for one made at start.</param>
    /// <param name="accounts">The account book the users log in with.</param>
    /// <param name="dpop">What turns on DPoP-bound tokens at the token endpoint (ADR-0223 decision 5), when <c>--dpop-required</c> is given.</param>
    /// <returns>The provider, or <see langword="null"/> when no <c>--oauth2-client</c> or <c>--oauth2-public-client</c> was given.</returns>
    internal static OpenIdProviderHost? Compose(
        SurlCommandLine commandLine, TimeProvider timeProvider, OAuth2SigningKey? signingKey, AccountBook accounts, OAuth2DpopBinding? dpop = null)
    {
        if (commandLine.OAuth2Clients.Count == 0 && commandLine.OAuth2PublicClients.Count == 0)
        {
            return null;
        }

        IProviderRandom random = commandLine.OAuth2Seed is { } seed ? new SeededProviderRandom(seed) : new CryptographicProviderRandom();
        var clients = ComposeClients(commandLine);
        var tokens = new OAuth2TokenBook(timeProvider, random);
        if (!IsOpenIdConnectOn(commandLine))
        {
            var endpoint = new ClientCredentialsTokenEndpoint(clients, tokens, commandLine.OAuth2TokenLifetimeSeconds, dpop: dpop);

            return new OpenIdProviderHost(endpoint, tokens, commandLine.OAuth2TokenPath, random);
        }

        return ComposeOpenIdConnect(commandLine, timeProvider, signingKey, accounts, random, clients, tokens, dpop);
    }

    /// <summary>
    /// Writes the loosening warnings, from the info level up, when a provider runs: <c>--oauth2-allow-http</c>,
    /// <c>--oauth2-allow-plain-pkce</c> and <c>--oauth2-seed</c>.
    /// </summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarnings(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || (commandLine.OAuth2Clients.Count == 0 && commandLine.OAuth2PublicClients.Count == 0))
        {
            return;
        }

        if (commandLine.OAuth2AllowHttp)
        {
            log.WriteLine("surl: warning: --oauth2-allow-http: OAuth 2.0 secrets and tokens may travel in clear text on a plain http listener");
        }

        if (commandLine.OAuth2AllowPlainPkce)
        {
            log.WriteLine("surl: warning: --oauth2-allow-plain-pkce: the plain PKCE method gives no protection when an authorization code is seen");
        }

        if (commandLine.OAuth2Seed is not null)
        {
            log.WriteLine("surl: warning: --oauth2-seed makes every OAuth 2.0 token and key predictable");
        }
    }

    private static (OAuth2SigningKey? Key, SurlExitCode ExitCode, string? FailureMessage) ReadSigningKey(string path, Func<string, byte[]> readFile)
    {
        string pem;
        try
        {
            pem = System.Text.Encoding.UTF8.GetString(readFile(path));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (null, SurlExitCode.CouldNotReadFile, $"(37) Could not read OAuth 2.0 signing key file {path}");
        }

        var key = OAuth2SigningKeyReader.TryRead(pem, out var problem);

        return key is null
            ? (null, SurlExitCode.CertificateProblem, $"(58) OAuth 2.0 signing key file {path}: {problem}")
            : (key, SurlExitCode.Ok, null);
    }

    private static bool IsOpenIdConnectOn(SurlCommandLine commandLine) =>
        commandLine.OAuth2PublicClients.Count > 0
        || commandLine.OAuth2RedirectUris.Count > 0
        || commandLine.OAuth2Users.Count > 0
        || commandLine.OAuth2SigningKeyFile is not null
        || commandLine.OAuth2Issuer is not null
        || commandLine.OAuth2TokenFormat == OAuth2TokenFormat.Jwt
        || commandLine.OAuth2RefreshLifetimeSeconds is not null
        || commandLine.OAuth2AllowPlainPkce
        || commandLine.OAuth2Seed is not null;

    private static OAuth2ClientBook ComposeClients(SurlCommandLine commandLine)
    {
        var clients = new OAuth2ClientBook();
        foreach (var client in commandLine.OAuth2Clients)
        {
            // The parser has refused a repeated id, so every client is new to the book.
            clients.Add(client.Id, client.Secret);
        }

        foreach (var id in commandLine.OAuth2PublicClients)
        {
            clients.AddPublic(id);
        }

        foreach (var redirect in commandLine.OAuth2RedirectUris)
        {
            // The parser has refused a redirect URI for a client it does not know.
            clients.AddRedirectUri(redirect.ClientId, redirect.Uri);
        }

        clients.KeepAsStarted();

        return clients;
    }

    private static OpenIdProviderHost ComposeOpenIdConnect(
        SurlCommandLine commandLine,
        TimeProvider timeProvider,
        OAuth2SigningKey? signingKey,
        AccountBook accounts,
        IProviderRandom random,
        OAuth2ClientBook clients,
        OAuth2TokenBook tokens,
        OAuth2DpopBinding? dpop)
    {
        var jwtIssuer = new OAuth2JwtIssuer(timeProvider, random, signingKey);
        var accessTokenIssuer = commandLine.OAuth2TokenFormat == OAuth2TokenFormat.Jwt ? jwtIssuer : null;
        var codes = new OAuth2CodeBook(timeProvider, random);
        var refreshTokens = new OAuth2RefreshTokenBook(
            timeProvider, random, commandLine.OAuth2RefreshLifetimeSeconds ?? OAuth2RefreshTokenBook.DefaultLifetimeSeconds);
        var devices = new OAuth2DeviceCodeBook(timeProvider, random);
        var endpoint = new ClientCredentialsTokenEndpoint(
            clients, tokens, commandLine.OAuth2TokenLifetimeSeconds, accessTokenIssuer, codes, jwtIssuer, devices, refreshTokens, dpop);
        var authorization = new OAuth2AuthorizationEndpoint(
            clients,
            codes,
            new AccountBookOAuth2UserDirectory(accounts.ForScheme("http"), commandLine.OAuth2Users),
            timeProvider,
            commandLine.OAuth2AllowPlainPkce);

        return new OpenIdProviderHost(
            endpoint,
            tokens,
            commandLine.OAuth2TokenPath,
            random,
            commandLine.OAuth2Issuer,
            accessTokenIssuer,
            authorization,
            new OAuth2DeviceAuthorizationEndpoint(clients, devices));
    }
}
