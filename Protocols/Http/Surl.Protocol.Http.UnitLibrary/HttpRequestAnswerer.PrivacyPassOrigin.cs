using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer serves a Privacy Pass origin (ADR-0224 decision 4, with the corrections its Log records from RFC 9577): a chosen path is
/// answered after the fault rules and before the routes, with no login, and only a request whose token verifies and is unspent goes on.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private const string PrivateTokenRequiredText = "private token required";

    private const string PrivateTokenMemoryFullText = "private token memory full";

    // A chosen path: a fault rule's chosen error first (a chosen status or a drop answers in place of the challenge and spends no
    // token), then the challenge or the token's judgement, then, for a token that was accepted, everything past the faults as an
    // anonymous caller: the upload limit, the routes and the content store. The login is never asked (ADR-0224: a token replaces it).
    internal async Task<HttpAnswer> AnswerPrivateTokenPathAsync(HttpRequest request, PrivacyPassOriginRequirement origin, CancellationToken cancellationToken)
    {
        var chosen = await FindChosenErrorAsync(request, accountName: null, verdictValues: [], readsRequestBody: true, cancellationToken);
        if (chosen.Answer is not null)
        {
            return chosen.Answer;
        }

        return JudgePrivateToken(chosen.Request, origin) is { } judged
            ? CutShort(chosen, judged)
            : await AnswerPastChosenErrorAsync(chosen, accountName: null, challenges: [], cancellationToken);
    }


    // Null when the token was accepted and spent; otherwise the answer that refuses the request.
    private HttpAnswer? JudgePrivateToken(HttpRequest request, PrivacyPassOriginRequirement origin)
    {
        var host = FieldValue(request, "Host") ?? request.Authority ?? string.Empty;
        var challenges = new Dictionary<ushort, TokenChallenge>();
        foreach (var tokenType in origin.ServedTypes)
        {
            if (!TokenChallengeBuilder.TryBuild(tokenType, origin.IssuerName ?? host, RequestPath(request.Target), host, out var challenge))
            {
                return Refuse(request, HttpStatus.BadRequest, null, [], $"{request.Method} {request.Target}: the request names no usable host, so no Privacy Pass challenge can be made");
            }

            challenges[tokenType] = challenge!;
        }

        var fieldValue = FieldValue(request, "Authorization");
        if (fieldValue is null || !NamesPrivateTokenScheme(fieldValue))
        {
            return PrivateTokenChallenge(request, origin, challenges, refusedFor: null, tokenBytes: []);
        }

        if (!PrivateTokenHeaders.TryReadAuthorization(fieldValue, out var tokenBytes))
        {
            return PrivateTokenChallenge(request, origin, challenges, "malformed", tokenBytes);
        }

        var result = origin.Check(tokenBytes, challenges);
        if (result != TokenCheckResult.Accepted)
        {
            return PrivateTokenChallenge(request, origin, challenges, PrivacyPassTokenChecker.ReasonName(result), tokenBytes);
        }

        return SpendPrivateToken(request, origin, challenges, tokenBytes);
    }

    // The token passed every check, so it has the nonce at the same place in both types; a nonce already spent is the last refusal, and a full set is not the client's fault.
    private HttpAnswer? SpendPrivateToken(HttpRequest request, PrivacyPassOriginRequirement origin, IReadOnlyDictionary<ushort, TokenChallenge> challenges, byte[] tokenBytes)
    {
        var keyId = origin.KeyIdFor(TokenTypeOf(tokenBytes));
        switch (origin.SpentTokens.Spend(tokenBytes.AsSpan(sizeof(ushort), BlindRsaTokenFormat.HashLength)))
        {
            case PrivacyPassSpendOutcome.AlreadySpent:
                return PrivateTokenChallenge(request, origin, challenges, "already-spent", tokenBytes);
            case PrivacyPassSpendOutcome.Full:
                context.Log.Note($"{request.Method} {request.Target}: 503, the Privacy Pass spent set is full ({PrivacyPassSpentTokens.Capacity} nonces); a valid token was not served");
                PublishPrivacyPass(request, PrivacyPassAction.TokenRefused, keyId, "memory-full");

                return PrivateTokenAnswer(request, HttpStatus.ServiceUnavailable, PrivateTokenMemoryFullText, []);
            default:
                context.Log.Note($"{request.Method} {request.Target}: Privacy Pass token accepted");
                PublishPrivacyPass(request, PrivacyPassAction.TokenAccepted, keyId, string.Empty);
                context.Events.Publish(new StoreChangedEvent(PrivacyPassOriginRequirement.StoreName, StoreChange.Written, $"spent/{origin.SpentTokens.Count}", null, context.ExchangeId));

                return null;
        }
    }

    // The 401 is the same whatever the reason; the reason is in the exchange log and the event only, so the answer teaches a client nothing.
    // No refusal reason means no token was offered: one challenge per served token type is the answer, and one ChallengeSent event for each.
    private HttpAnswer PrivateTokenChallenge(HttpRequest request, PrivacyPassOriginRequirement origin, IReadOnlyDictionary<ushort, TokenChallenge> challenges, string? refusedFor, byte[] tokenBytes)
    {
        context.Log.Note($"{request.Method} {request.Target}: 401, Privacy Pass {(refusedFor is null ? "challenge sent" : $"token refused ({refusedFor})")}");
        if (refusedFor is null)
        {
            foreach (var tokenType in origin.ServedTypes)
            {
                PublishPrivacyPass(request, PrivacyPassAction.ChallengeSent, origin.KeyIdFor(tokenType), string.Empty);
            }
        }
        else
        {
            PublishPrivacyPass(request, PrivacyPassAction.TokenRefused, origin.KeyIdFor(TokenTypeOf(tokenBytes)), refusedFor);
        }

        return PrivateTokenAnswer(request, HttpStatus.Unauthorized, PrivateTokenRequiredText, [.. origin.ServedTypes.Select(tokenType => origin.FormatChallenge(tokenType, challenges[tokenType]))]);
    }

    private static ushort TokenTypeOf(byte[] tokenBytes) =>
        tokenBytes.Length >= sizeof(ushort) ? BinaryPrimitives.ReadUInt16BigEndian(tokenBytes) : (ushort)0;

    // A 4xx or 5xx with a fixed text and no-store; a request that announced a body, never read, closes the connection as a refused login does.
    private HttpAnswer PrivateTokenAnswer(HttpRequest request, HttpStatus status, string text, IReadOnlyList<string> challenges)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", HttpErrorText.ContentType),
            new("Content-Length", bytes.Length.ToString(CultureInfo.InvariantCulture)),
            new("Cache-Control", "no-store"),
        ];
        var body = request.Method == "HEAD" ? HttpAnswerBody.None : new HttpAnswerBody.Bytes(bytes);

        return new HttpAnswer(status, AddChallenges(fields, challenges), body, IsRefusal: request.Body.IsAnnounced, LeavesRequestBodyUnread: false);
    }

    // The scheme word of an Authorization field, compared without case (RFC 9110 section 11.1).
    private static bool NamesPrivateTokenScheme(string fieldValue)
    {
        var end = fieldValue.AsSpan().IndexOfAny(' ', '\t');
        var scheme = end < 0 ? fieldValue.AsSpan() : fieldValue.AsSpan(0, end);

        return scheme.Equals(PrivateTokenHeaders.Scheme, StringComparison.OrdinalIgnoreCase);
    }
}
