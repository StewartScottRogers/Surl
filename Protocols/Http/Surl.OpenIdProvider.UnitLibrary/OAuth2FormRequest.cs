using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// A POST of <c>application/x-www-form-urlencoded</c> parameters made to an OAuth 2.0 endpoint (RFC 6749 section 3.2), read: the
/// one <c>Authorization</c> field, if any, and the parameters of the body.
/// </summary>
/// <param name="Authorization">The value of the single <c>Authorization</c> field, or <see langword="null"/> when there is none.</param>
/// <param name="Form">The body's parameters, none of them repeated.</param>
internal sealed record OAuth2FormRequest(string? Authorization, Dictionary<string, string> Form)
{
    private const int MaxBodyBytes = 8192;
    private const string FormContentType = "application/x-www-form-urlencoded";

    /// <summary>
    /// Reads a request.
    /// </summary>
    /// <param name="request">The request, whichever HTTP version carried it.</param>
    /// <param name="cancellationToken">Cuts the body read off.</param>
    /// <returns>The request, or <see langword="null"/> for one that is not a well-formed form POST.</returns>
    public static async Task<OAuth2FormRequest?> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var authorizations = request.Fields.Where(field => IsField(field, "Authorization")).Select(field => field.Value).ToList();
        var contentType = request.Fields.FirstOrDefault(field => IsField(field, "Content-Type")).Value;
        if (request.Method != "POST" || !IsFormContentType(contentType) || authorizations.Count > 1)
        {
            return null;
        }

        var form = await ReadFormAsync(request.Body, cancellationToken);

        return form is null ? null : new OAuth2FormRequest(authorizations.FirstOrDefault(), form);
    }

    private static bool IsField(KeyValuePair<string, string> field, string name) =>
        string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase);

    private static bool IsFormContentType(string? contentType) =>
        contentType is not null
        && string.Equals(contentType.Split(';')[0].Trim(), FormContentType, StringComparison.OrdinalIgnoreCase);

    private static async Task<Dictionary<string, string>?> ReadFormAsync(IHttpRequestBody body, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        if (body.IsAnnounced && body.IsReadable
            && await body.CopyToAsync(buffer, cancellationToken) != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return null;
        }

        return buffer.Length > MaxBodyBytes ? null : OAuth2Form.Parse(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
    }
}
