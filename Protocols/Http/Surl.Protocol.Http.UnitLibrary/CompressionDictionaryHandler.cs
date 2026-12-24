using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Serves compression dictionaries on top of the answers below it (RFC 9842; ADR-0214 decisions 3 to 5): adds
/// <c>Use-As-Dictionary</c> to the <c>200</c> answer to a <c>GET</c> or <c>HEAD</c> of a dictionary's path; adds
/// <c>Vary: Accept-Encoding, Available-Dictionary</c> (merged with an existing <c>Vary</c>) to every <c>200</c> and <c>304</c> answer
/// to a <c>GET</c> or <c>HEAD</c> of a path that fits some dictionary's <c>match</c>; and answers a whole content-store file of at most
/// 4 MiB as <c>dcz</c> or <c>dcb</c> when the request names a dictionary that fits it and offers the coding. A <c>HEAD</c> gets the head the
/// <c>GET</c> would (the encoded <c>Content-Length</c>, <c>Content-Encoding</c>, coded <c>ETag</c> and <c>Vary</c>) and no body, from
/// <see cref="HttpAnswer.HeadSource"/>, and is recorded as a use like the <c>GET</c>. Other statuses, methods and paths are returned as they are.
/// </summary>
/// <param name="handler">The handler whose answers are changed.</param>
/// <param name="rules">The dictionaries.</param>
/// <param name="exchangeId">The exchange of the requests answered, which each recorded use and miss names.</param>
internal sealed class CompressionDictionaryHandler(IHttpRequestHandler handler, CompressionDictionaryRules rules, long? exchangeId = null) : IHttpRequestHandler
{
    private const string VaryValue = "Accept-Encoding, Available-Dictionary";

    /// <inheritdoc/>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var answer = await handler.AnswerAsync(request, cancellationToken);
        if (answer.Status.Code is not (200 or 304) || request.Method is not ("GET" or "HEAD"))
        {
            return answer;
        }

        var path = CookieHandler.PathOf(request.Target);
        if (rules.RuleForDictionaryAt(path) is { } rule)
        {
            answer = answer.Status.Code == 200 ? answer with { Fields = [.. answer.Fields, new("Use-As-Dictionary", rule.UseAsDictionaryValue)] } : answer;
        }
        else if (answer.Status.Code == 200 && await TryEncodeAsync(request, answer, cancellationToken) is { } encoded)
        {
            answer = encoded;
        }

        return rules.AnyMatches(path) ? answer with { Fields = WithVary(answer.Fields) } : answer;
    }

    // The whole file as dcz or dcb, or null when the answer is not one (a range, a route, a file past 4 MiB, an encoded
    // answer), the request offers no coding or names no dictionary that fits.
    private async Task<HttpAnswer?> TryEncodeAsync(HttpRequest request, HttpAnswer answer, CancellationToken cancellationToken)
    {
        if (WholeFileOf(request, answer) is not { } file
            || file.Range.FirstByte != 0
            || file.Range.ByteCount != file.Range.FileLength
            || file.Range.ByteCount > CompressionDictionaryCoding.MaxFileBytes
            || answer.Fields.Any(field => field.Key.Equals("Content-Encoding", StringComparison.OrdinalIgnoreCase))
            || CompressionDictionaryCoding.Choose(request.Fields) is not { } coding)
        {
            return null;
        }

        var lookup = await rules.FindAsync(request, answer.Fields, cancellationToken);
        var pagePath = CookieHandler.PathOf(request.Target);
        if (lookup is not { IsFound: true, Dictionary: { } dictionary, Hash: { } hash })
        {
            if (lookup.MissReason is { } reason)
            {
                rules.RecordUse(new CompressionDictionaryUse(pagePath, null, coding, reason, lookup.DictionaryId, 0, 0, exchangeId));
            }

            return null;
        }

        using var content = new MemoryStream();
        await file.Store.CopyFileBytesAsync(file.Mapping, file.Range, content, cancellationToken);
        var body = CompressionDictionaryCoding.Encode(coding, dictionary, hash, content.ToArray());
        rules.RecordUse(new CompressionDictionaryUse(pagePath, lookup.Rule!.Path, coding, null, lookup.DictionaryId, content.Length, body.Length, exchangeId));

        return answer with
        {
            Fields = [.. answer.Fields.Select(field => Recoded(field, coding, body.Length)), new("Content-Encoding", coding)],
            Body = request.Method == "GET" ? new HttpAnswerBody.Bytes(body) : HttpAnswerBody.None,
            HeadSource = null,
        };
    }

    // The file a GET's answer sends, or the one the answer to a HEAD says a GET would send (HttpAnswer.HeadSource), so the
    // head carries the encoded length and tag without the login or the share rules being asked again (RFC 9110 section 9.3.2).
    private static HttpAnswerBody.ContentFile? WholeFileOf(HttpRequest request, HttpAnswer answer) => request.Method switch
    {
        "GET" => answer.Body as HttpAnswerBody.ContentFile,
        _ => answer.HeadSource,
    };

    // Content-Length becomes the encoded body's, and a strong or weak entity tag names the coding too, since the encoded bytes
    // are another representation (RFC 9110 section 8.8.3).
    private static KeyValuePair<string, string> Recoded(KeyValuePair<string, string> field, string coding, int encodedLength)
    {
        if (field.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
        {
            return new(field.Key, encodedLength.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return field.Key.Equals("ETag", StringComparison.OrdinalIgnoreCase) && field.Value.EndsWith('"')
            ? new(field.Key, field.Value[..^1] + "-" + coding + "\"")
            : field;
    }

    // Accept-Encoding and Available-Dictionary added to Vary (RFC 9110 section 12.5.5), after the tokens it has; a Vary: * stays.
    private static KeyValuePair<string, string>[] WithVary(IReadOnlyList<KeyValuePair<string, string>> fields)
    {
        var varyIndexes = Enumerable.Range(0, fields.Count).Where(index => fields[index].Key.Equals("Vary", StringComparison.OrdinalIgnoreCase)).ToArray();
        var tokens = varyIndexes.SelectMany(index => fields[index].Value.Split(',')).Select(token => token.Trim()).ToArray();
        if (varyIndexes.Length == 0)
        {
            return [.. fields, new("Vary", VaryValue)];
        }

        var missing = new[] { "Accept-Encoding", "Available-Dictionary" }
            .Where(wanted => !tokens.Contains(wanted, StringComparer.OrdinalIgnoreCase))
            .ToArray();
        var result = fields.ToArray();
        if (!tokens.Contains("*") && missing.Length > 0)
        {
            result[varyIndexes[0]] = new(fields[varyIndexes[0]].Key, fields[varyIndexes[0]].Value + ", " + string.Join(", ", missing));
        }

        return result;
    }
}
