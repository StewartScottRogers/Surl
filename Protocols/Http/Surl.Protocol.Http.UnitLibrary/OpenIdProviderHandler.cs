using Surl.HttpServing;
using Surl.OpenIdProvider;
using Surl.Protocol.Abstractions;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// Answers a request made to a path the OpenID provider claims from the provider, and hands every other request to
/// the answerer unchanged (ADR-0211, decision 2). A claimed path is not behind the server's login, since the endpoint
/// authenticates its own client; a fault rule's chosen error applies to it first, as to every HTTP path, and shadows a served file
/// or a route of the same path.
/// </summary>
/// <param name="answerer">The answerer that handles every unclaimed request and finds the fault rule's chosen error.</param>
/// <param name="provider">The provider whose claimed paths are answered here.</param>
/// <param name="context">The exchange, whose listener is the issuer when the provider has none chosen.</param>
internal sealed class OpenIdProviderHandler(HttpRequestAnswerer answerer, OpenIdProviderHost provider, ExchangeContext context) : IHttpRequestHandler
{
    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!provider.Claims(HttpRequestAnswerer.RequestPath(request.Target)))
        {
            return await answerer.AnswerAsync(request, cancellationToken);
        }

        var chosen = await answerer.AnswerChosenErrorAsync(request, accountName: null, verdictValues: [], cancellationToken);

        return chosen.Answer ?? answerer.CutShort(chosen, await provider.AnswerAsync(request, cancellationToken, ListenerOrigin.Of(context), context.ExchangeId));
    }
}
