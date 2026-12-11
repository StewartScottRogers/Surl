using Surl.Cli;
using Surl.Output;
using Surl.OpenIdProvider;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--oauth2-client</c>, <c>--oauth2-token-path</c> and <c>--oauth2-token-lifetime</c> (ADR-0211 decision 3):
/// the instance's one OpenID provider, which the HTTP/1.x, HTTP/2 and HTTP/3 servers share, and the start warning for
/// <c>--oauth2-allow-http</c>. Without a client there is no provider.
/// </summary>
internal static class OAuth2Composition
{
    /// <summary>
    /// Makes the provider: the clients with only the hash of each secret kept, one token book on the injected clock, and the
    /// client credentials endpoint at the chosen path and lifetime.
    /// </summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="timeProvider">The clock every token expiry comes from.</param>
    /// <returns>The provider, or <see langword="null"/> when no <c>--oauth2-client</c> was given.</returns>
    internal static OpenIdProviderHost? Compose(SurlCommandLine commandLine, TimeProvider timeProvider)
    {
        if (commandLine.OAuth2Clients.Count == 0)
        {
            return null;
        }

        var clients = new OAuth2ClientBook();
        foreach (var client in commandLine.OAuth2Clients)
        {
            // The parser has refused a repeated id, so every client is new to the book.
            clients.Add(client.Id, client.Secret);
        }

        clients.KeepAsStarted();
        var tokens = new OAuth2TokenBook(timeProvider, new CryptographicProviderRandom());
        var endpoint = new ClientCredentialsTokenEndpoint(clients, tokens, commandLine.OAuth2TokenLifetimeSeconds);
        return new OpenIdProviderHost(endpoint, tokens, commandLine.OAuth2TokenPath);
    }

    /// <summary>Writes the loosening warning for <c>--oauth2-allow-http</c>, from the info level up, when a provider runs.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarnings(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info || commandLine.OAuth2Clients.Count == 0 || !commandLine.OAuth2AllowHttp)
        {
            return;
        }

        log.WriteLine("surl: warning: --oauth2-allow-http: OAuth 2.0 secrets and tokens may travel in clear text on a plain http listener");
    }
}