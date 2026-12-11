namespace Surl.Cli;

/// <summary>
/// One <c>--oauth2-client</c> (ADR-0211 decision 3): a client id and its secret, split at the first <c>:</c>.
/// <c>Surl.Composition</c> hands them to the OAuth 2.0 provider's client book, which keeps only a hash of the secret.
/// </summary>
/// <param name="Id">The client id, 1 to 128 printable ASCII characters, never holding <c>:</c>.</param>
/// <param name="Secret">The client's secret in clear, 1 to 256 printable ASCII characters; may hold <c>:</c>.</param>
public sealed record OAuth2ClientCredential(string Id, string Secret)
{
    /// <summary>
    /// Names the client without its secret, so no log or exception text can hold one.
    /// </summary>
    /// <returns><c>OAuth2ClientCredential { Id = &lt;id&gt; }</c>.</returns>
    public override string ToString() => $"OAuth2ClientCredential {{ Id = {Id} }}";
}
