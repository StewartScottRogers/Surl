using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Answers a request for an Oblivious HTTP relay resource (ADR-0215 decision 4) and hands every other request on unchanged. It sits outside
/// every other handler, as the gateway does: the outer exchange is anonymous (the relay forwards no credentials) and a fault rule's chosen error
/// applies to it first.
/// </summary>
/// <param name="inner">The handler of every other request.</param>
/// <param name="answerer">The answerer that finds the fault rule's chosen error and writes the relay's own answers.</param>
/// <param name="relays">The relays; a request meets the one that claims its path.</param>
internal sealed class ObliviousRelayHandler(IHttpRequestHandler inner, HttpRequestAnswerer answerer, IReadOnlyList<ObliviousRelayEndpoint> relays) : IHttpRequestHandler
{
    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var path = HttpRequestAnswerer.RequestPath(request.Target);
        var relay = relays.FirstOrDefault(candidate => candidate.ClaimsPath(path));
        if (relay is null)
        {
            return await inner.AnswerAsync(request, cancellationToken);
        }

        var chosen = await answerer.AnswerChosenErrorAsync(request, accountName: null, verdictValues: [], cancellationToken);

        return chosen.Answer ?? answerer.CutShort(chosen, await answerer.AnswerObliviousRelayAsync(request, relay, cancellationToken));
    }
}
