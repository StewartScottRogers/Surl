using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Answers a request for the Privacy Pass issuer directory (RFC 9578 section 4) and hands every other request on unchanged
/// (ADR-0224 decision 3). The directory is anonymous, so it is answered before the login; a fault rule's chosen error applies to
/// it first, as to every HTTP path.
/// </summary>
/// <param name="inner">The handler of every other request.</param>
/// <param name="answerer">The answerer that finds the fault rule's chosen error and writes the directory's answer.</param>
/// <param name="endpoint">The issuer whose directory is served.</param>
internal sealed class PrivacyPassDirectoryHandler(IHttpRequestHandler inner, HttpRequestAnswerer answerer, PrivacyPassIssuerEndpoint endpoint) : IHttpRequestHandler
{
    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!PrivacyPassIssuerEndpoint.ClaimsDirectory(HttpRequestAnswerer.RequestPath(request.Target)))
        {
            return await inner.AnswerAsync(request, cancellationToken);
        }

        var chosen = await answerer.AnswerChosenErrorAsync(request, accountName: null, verdictValues: [], cancellationToken);

        return chosen.Answer ?? answerer.CutShort(chosen, answerer.AnswerPrivacyPassDirectory(request, endpoint));
    }
}
