using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Answers a request for a path a Privacy Pass origin chose (ADR-0224 decision 4) and hands every other request on unchanged. It sits
/// before the login, so a chosen path needs a token and no login, and before the routes, so a route or a response field rule cannot
/// answer a chosen path without one; a fault rule's chosen error is applied first, in the answerer, and spends no token.
/// </summary>
/// <param name="inner">The handler of every other request.</param>
/// <param name="answerer">The answerer that judges the token and, once it is accepted, answers the request past the fault rules.</param>
/// <param name="origin">The origin: its key, chosen paths and spent set.</param>
internal sealed class PrivacyPassOriginHandler(IHttpRequestHandler inner, HttpRequestAnswerer answerer, PrivacyPassOriginRequirement origin) : IHttpRequestHandler
{
    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        return origin.Claims(HttpRequestAnswerer.RequestPath(request.Target))
            ? await answerer.AnswerPrivateTokenPathAsync(request, origin, cancellationToken)
            : await inner.AnswerAsync(request, cancellationToken);
    }
}
