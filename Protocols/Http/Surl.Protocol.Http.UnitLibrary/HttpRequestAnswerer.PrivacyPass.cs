using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// How the answerer serves the Privacy Pass issuer (ADR-0224 decision 3, with the corrections its Log records from RFC 9578): the
/// directory before the login, and issuance on the request path after the login, the fault rules and the routes.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private static readonly HttpStatus UnprocessableContent = new(422, "Unprocessable Content");

    private static readonly HttpStatus InternalServerError = new(500, "Internal Server Error");

    private const string DirectoryAllow = "GET, HEAD";

    private const string IssuanceFailedText = "issuance failed";

    // 200 with the directory (RFC 9578 section 4); a HEAD has the head only; any other method is 405 with Allow.
    internal HttpAnswer AnswerPrivacyPassDirectory(HttpRequest request, PrivacyPassIssuerEndpoint endpoint)
    {
        if (request.Method is not ("GET" or "HEAD"))
        {
            return Refuse(request, HttpStatus.MethodNotAllowed, DirectoryAllow, [], $"{request.Method} {request.Target}: the issuer directory answers GET and HEAD only");
        }

        context.Log.Note($"{request.Method} {request.Target}: 200, the Privacy Pass issuer directory");
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", IssuerDirectory.MediaType),
            new("Content-Length", endpoint.DirectoryBytes.Length.ToString(CultureInfo.InvariantCulture)),
            new("Cache-Control", "max-age=86400"),
        ];
        HttpAnswerBody body = request.Method == "HEAD" ? HttpAnswerBody.None : new HttpAnswerBody.Bytes(endpoint.DirectoryBytes);

        return new HttpAnswer(HttpStatus.Ok, fields, body, IsRefusal: false, LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    // The paths an instance's own features claim, after the routes: the Privacy Pass issuance path and the OTLP receiver's three.
    private async Task<HttpAnswer?> AnswerClaimedPathAsync(HttpRequest request, IReadOnlyList<string> challenges, CancellationToken cancellationToken) =>
        await AnswerPrivacyPassIssuanceAsync(request, challenges, cancellationToken) ?? await AnswerOtlpAsync(request, challenges, cancellationToken);

    // Null when the instance is no issuer or the path is not the request path. The refusals never echo the request.
    private async Task<HttpAnswer?> AnswerPrivacyPassIssuanceAsync(HttpRequest request, IReadOnlyList<string> challenges, CancellationToken cancellationToken)
    {
        if (privacyPassIssuer is null || !privacyPassIssuer.ClaimsRequestPath(RequestPath(request.Target)))
        {
            return null;
        }

        var refusal = RefuseUnissuableRequest(request, challenges);
        if (refusal is not null)
        {
            return refusal;
        }

        using var captured = new CappedCaptureStream(PrivacyPassIssuerEndpoint.MaxBodyBytes);
        var bodyOutcome = request.Body.IsAnnounced
            ? await request.Body.CopyToAsync(captured, cancellationToken)
            : HttpRequestBodyDiscardOutcome.Discarded;
        if (bodyOutcome != HttpRequestBodyDiscardOutcome.Discarded)
        {
            return RefuseBody(request, bodyOutcome, challenges);
        }

        return captured.IsTruncated
            ? RefuseIssuanceTooLarge(request, challenges, $"the body went past the Privacy Pass request limit of {PrivacyPassIssuerEndpoint.MaxBodyBytes} bytes")
            : Issue(request, privacyPassIssuer, captured.Content(), challenges);
    }

    // The method, the media types and the declared size, judged before any body byte is read; null when the request may be read.
    private HttpAnswer? RefuseUnissuableRequest(HttpRequest request, IReadOnlyList<string> challenges)
    {
        if (request.Method != "POST")
        {
            return Refuse(request, HttpStatus.MethodNotAllowed, "POST", challenges, $"{request.Method} {request.Target}: the Privacy Pass issuer answers POST only");
        }

        if (!request.Body.IsReadable)
        {
            return Refuse(request, HttpStatus.BadRequest, null, challenges, $"{request.Method} {request.Target}: the body's framing is not one the server reads");
        }

        if (!IsMediaType(FieldValue(request, "Content-Type"), PrivacyPassIssuerEndpoint.RequestMediaType) || !AcceptsPrivacyPassResponse(request))
        {
            PublishIssuanceRefused(request, "unsupported-media-type");

            return Refuse(request, UnsupportedMediaTypeStatus, null, challenges, $"{request.Method} {request.Target}: the Privacy Pass issuer takes {PrivacyPassIssuerEndpoint.RequestMediaType} and answers {PrivacyPassIssuerEndpoint.ResponseMediaType}");
        }

        return request.Body.AnnouncedLength > PrivacyPassIssuerEndpoint.MaxBodyBytes
            ? RefuseIssuanceTooLarge(request, challenges, $"the {request.Body.AnnouncedLength}-byte body is past the Privacy Pass request limit of {PrivacyPassIssuerEndpoint.MaxBodyBytes} bytes")
            : null;
    }

    private HttpAnswer RefuseIssuanceTooLarge(HttpRequest request, IReadOnlyList<string> challenges, string why)
    {
        PublishIssuanceRefused(request, "too-large");

        return RefuseTooLarge(request, challenges, why);
    }

    private void PublishIssuanceRefused(HttpRequest request, string reason) =>
        PublishPrivacyPass(request, PrivacyPassAction.IssuanceRefused, privacyPassIssuer!.PrimaryKeyId, reason);

    private static string IssuanceFaultName(IssuanceFault fault) => fault switch
    {
        IssuanceFault.TruncatedRequest => "truncated-request",
        IssuanceFault.UnsupportedType => "unsupported-type",
        IssuanceFault.UnknownKeyId => "unknown-key-id",
        _ => "out-of-range",
    };

    private HttpAnswer Issue(HttpRequest request, PrivacyPassIssuerEndpoint endpoint, byte[] requestBytes, IReadOnlyList<string> challenges)
    {
        IssuanceFault fault;
        byte[] response;
        byte[] keyId;
        try
        {
            (fault, response, keyId) = IssueByTokenType(endpoint, requestBytes);
        }
        catch (CryptographicException)
        {
            context.Log.Note($"{request.Method} {request.Target}: 500, the blind signature failed the RSA check");

            return WithChosenBody(request, ReadBodyErrorAnswer(request, InternalServerError, challenges), IssuanceFailedText);
        }

        if (fault != IssuanceFault.None)
        {
            context.Log.Note($"{request.Method} {request.Target}: 422, the token request was refused ({fault})");
            PublishPrivacyPass(request, PrivacyPassAction.IssuanceRefused, keyId, IssuanceFaultName(fault));

            return ReadBodyErrorAnswer(request, UnprocessableContent, challenges);
        }

        context.Log.Note($"{request.Method} {request.Target}: 200, a token response was signed");
        PublishPrivacyPass(request, PrivacyPassAction.TokenIssued, keyId, string.Empty);
        List<KeyValuePair<string, string>> fields =
        [
            new("Date", FormatHttpDate(Now())),
            new("Server", HttpResponseHead.ServerName),
            new("Content-Type", PrivacyPassIssuerEndpoint.ResponseMediaType),
            new("Content-Length", response.Length.ToString(CultureInfo.InvariantCulture)),
            new("Cache-Control", "no-store"),
        ];

        return new HttpAnswer(HttpStatus.Ok, AddChallenges(fields, challenges), new HttpAnswerBody.Bytes(response), IsRefusal: false, LeavesRequestBodyUnread: false);
    }

    // The request names its own token type: type 1 goes to the VOPRF issuer when there is one, everything else to the blind RSA issuer;
    // an endpoint with no issuer for the request refuses it as an unsupported type.
    private static (IssuanceFault Fault, byte[] Response, byte[] KeyId) IssueByTokenType(PrivacyPassIssuerEndpoint endpoint, byte[] requestBytes)
    {
        if (endpoint.VoprfIssuer is { } voprf && requestBytes.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(requestBytes) == VoprfTokenFormat.TokenType)
        {
            return (voprf.Issue(requestBytes, out var voprfResponse), voprfResponse, voprf.TokenKey.KeyId.ToArray());
        }

        if (endpoint.Issuer is { } blindRsa)
        {
            return (blindRsa.Issue(requestBytes, out var blindRsaResponse), blindRsaResponse, blindRsa.TokenKey.KeyId.ToArray());
        }

        return (IssuanceFault.UnsupportedType, [], endpoint.PrimaryKeyId);
    }

    // A 4xx or 5xx with ADR-0186's text after the request's body was read, so the connection goes on.
    private HttpAnswer ReadBodyErrorAnswer(HttpRequest request, HttpStatus status, IReadOnlyList<string> challenges) =>
        new(status, ErrorTextAnswerFields(status, null, challenges), ErrorTextBody(request, status), IsRefusal: false, LeavesRequestBodyUnread: false);

    private static bool IsMediaType(string? fieldValue, string mediaType) =>
        fieldValue is not null && string.Equals(fieldValue.Split(';')[0].Trim(), mediaType, StringComparison.OrdinalIgnoreCase);

    // No Accept field, or one that admits the response's media type, a range that covers it, or any type (RFC 9110 section 12.5.1).
    private static bool AcceptsPrivacyPassResponse(HttpRequest request) =>
        FieldValue(request, "Accept") is not { } accept
        || accept.Split(',').Select(range => range.Split(';')[0].Trim()).Any(range =>
            range is "*/*" or "application/*" || string.Equals(range, PrivacyPassIssuerEndpoint.ResponseMediaType, StringComparison.OrdinalIgnoreCase));
}
