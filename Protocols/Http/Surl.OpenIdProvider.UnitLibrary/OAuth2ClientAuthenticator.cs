namespace Surl.OpenIdProvider;

/// <summary>
/// Authenticates the client of a token or device authorization request (RFC 6749 section 2.3.1): by HTTP Basic or by
/// <c>client_id</c> and <c>client_secret</c> in the body, and, where the grant allows it, a public client by <c>client_id</c> alone.
/// </summary>
/// <param name="clients">The clients that may authenticate.</param>
internal sealed class OAuth2ClientAuthenticator(OAuth2ClientBook clients)
{
    /// <summary>
    /// Authenticates a client.
    /// </summary>
    /// <param name="authorization">The <c>Authorization</c> field's value, or <see langword="null"/>.</param>
    /// <param name="form">The request's parameters.</param>
    /// <param name="allowPublic">Whether a public client may authenticate with <c>client_id</c> alone.</param>
    /// <returns>The client's id, or <see langword="null"/> when authentication failed.</returns>
    public string? Authenticate(string? authorization, Dictionary<string, string> form, bool allowPublic)
    {
        var credentials = authorization is not null ? ReadBasicCredentials(authorization) : ReadBodyCredentials(form);
        if (credentials is { } client && clients.Authenticate(client.Id, client.Secret))
        {
            return client.Id;
        }

        var isPublicClient = allowPublic && authorization is null && credentials is null
            && form.TryGetValue("client_id", out var publicId) && clients.IsPublic(publicId);

        return isPublicClient ? form["client_id"] : null;
    }

    private static (string Id, string Secret)? ReadBodyCredentials(Dictionary<string, string> form) =>
        form.TryGetValue("client_id", out var id) && form.TryGetValue("client_secret", out var secret) ? (id, secret) : null;

    private static (string Id, string Secret)? ReadBasicCredentials(string authorization) =>
        BasicAuthorization.Read(authorization) is { } credentials
            ? (OAuth2Form.Decode(credentials.UserId), OAuth2Form.Decode(credentials.Password))
            : null;
}
