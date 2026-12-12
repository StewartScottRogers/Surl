using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Adds <c>Use-As-Dictionary</c> to the <c>200</c> answer to a <c>GET</c> or <c>HEAD</c> of a compression dictionary's path
/// (RFC 9842 section 2.1; ADR-0214 decision 3), after the fields the answer already has. A <c>206</c>, a <c>304</c>, an error,
/// any other method and any other path are returned as they are, and the body is never changed.
/// </summary>
/// <param name="handler">The handler whose answers are marked.</param>
/// <param name="rules">The dictionaries.</param>
internal sealed class CompressionDictionaryHandler(IHttpRequestHandler handler, CompressionDictionaryRules rules) : IHttpRequestHandler
{
    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var answer = await handler.AnswerAsync(request, cancellationToken);
        if (answer.Status.Code != 200 || request.Method is not ("GET" or "HEAD"))
        {
            return answer;
        }

        return rules.RuleForDictionaryAt(CookieHandler.PathOf(request.Target)) is { } rule
            ? answer with { Fields = [.. answer.Fields, new("Use-As-Dictionary", rule.UseAsDictionaryValue)] }
            : answer;
    }
}
