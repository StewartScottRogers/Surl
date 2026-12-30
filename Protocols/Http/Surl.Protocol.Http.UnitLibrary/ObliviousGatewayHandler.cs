using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Answers a request for an Oblivious HTTP gateway resource (ADR-0215 decision 3) and hands every other request on unchanged. It sits
/// outside every other handler: the outer exchange is anonymous (the relay forwards no credentials), a fault rule's chosen error
/// applies to it first, and the request sealed inside it is answered by <paramref name="inner"/>, the whole chain a request that arrived
/// on a socket meets, so files, routes, logins, cookies, response fields and faults apply to it.
/// </summary>
/// <param name="inner">The handler of every other request, and of every inner request.</param>
/// <param name="answerer">The answerer that finds the fault rule's chosen error and writes the gateway's own answers.</param>
/// <param name="endpoint">The gateway.</param>
internal sealed class ObliviousGatewayHandler(IHttpRequestHandler inner, HttpRequestAnswerer answerer, ObliviousGatewayEndpoint endpoint) : IHttpRequestHandler
{
    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!endpoint.ClaimsPath(HttpRequestAnswerer.RequestPath(request.Target)))
        {
            return await inner.AnswerAsync(request, cancellationToken);
        }

        var chosen = await answerer.AnswerChosenErrorAsync(request, accountName: null, verdictValues: [], cancellationToken);

        return chosen.Answer ?? answerer.CutShort(chosen, await answerer.AnswerObliviousGatewayAsync(request, endpoint, inner, cancellationToken));
    }
}
