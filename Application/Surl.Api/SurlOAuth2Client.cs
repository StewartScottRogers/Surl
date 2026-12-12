namespace Surl.Api;

/// <summary>
/// An OAuth 2.0 client that may ask the token endpoint for a client credentials token (<c>--oauth2-client id:secret</c>,
/// ADR-0211 decision 3), held in <see cref="SurlServerOptions.OAuth2Clients"/>.
/// </summary>
/// <param name="Id">The client id; not null, and without a <c>:</c>, since <c>--oauth2-client</c> splits at the first one.</param>
/// <param name="Secret">The client's secret; not null. The provider keeps only a hash of it.</param>
public sealed record SurlOAuth2Client(string Id, string Secret)
{
    /// <summary>Names the client without its secret, so no log or exception text can hold one.</summary>
    /// <returns><c>SurlOAuth2Client { Id = &lt;id&gt; }</c>.</returns>
    public override string ToString() => $"SurlOAuth2Client {{ Id = {Id} }}";
}
