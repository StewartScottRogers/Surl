using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Adds each configured <see cref="ResponseHeaderDefinition"/> whose path pattern matches the request to the answer another
/// handler gives, after every field that answer already has and in the order configured; a repeated or already present name
/// stays two lines (ADR-0209 decisions 3 and 4). An answer no pattern matches is returned as it is.
/// </summary>
/// <param name="handler">The handler whose answers gain the fields.</param>
/// <param name="responseHeaders">The fields to add, in the order written.</param>
internal sealed class ResponseHeaderHandler(IHttpRequestHandler handler, IReadOnlyList<ResponseHeaderDefinition> responseHeaders) : IHttpRequestHandler
{
    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var answer = await handler.AnswerAsync(request, cancellationToken);
        var fields = responseHeaders
            .Where(header => header.MatchesTarget(request.Target))
            .Select(header => new KeyValuePair<string, string>(header.Name, header.Value))
            .ToArray();

        return fields.Length == 0 ? answer : answer with { Fields = [.. answer.Fields, .. fields] };
    }
}
