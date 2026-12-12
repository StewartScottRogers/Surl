using System.Buffers;
using System.Text.Json;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The JSON answers of the token and device authorization endpoints (RFC 6749 sections 5.1 and 5.2): never cached, and an error
/// carries only its fixed code and description.
/// </summary>
internal static class OAuth2Answers
{
    /// <summary>
    /// Answers with an error.
    /// </summary>
    /// <param name="request">The request answered.</param>
    /// <param name="error">The error.</param>
    /// <param name="challenges">Whether to answer <c>401</c> with a Basic challenge rather than <c>400</c>.</param>
    /// <param name="dpopNonce">The nonce to send in <c>DPoP-Nonce</c> (RFC 9449 section 8), or <see langword="null"/> to send none.</param>
    /// <returns>The answer.</returns>
    public static HttpAnswer Error(HttpRequest request, OAuth2Error error, bool challenges, string? dpopNonce = null)
    {
        var answer = Json(request, challenges ? HttpStatus.Unauthorized : HttpStatus.BadRequest, challenges, writer =>
        {
            writer.WriteString("error", OAuth2ErrorText.Code(error));
            writer.WriteString("error_description", OAuth2ErrorText.Description(error));
        });

        return dpopNonce is null ? answer : answer with { Fields = [.. answer.Fields, new("DPoP-Nonce", dpopNonce)] };
    }

    /// <summary>
    /// Answers with a JSON object.
    /// </summary>
    /// <param name="request">The request answered.</param>
    /// <param name="status">The status.</param>
    /// <param name="challenges">Whether to add the Basic challenge.</param>
    /// <param name="writeMembers">Writes the object's members.</param>
    /// <returns>The answer.</returns>
    public static HttpAnswer Json(HttpRequest request, HttpStatus status, bool challenges, Action<Utf8JsonWriter> writeMembers)
    {
        var json = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writeMembers(writer);
            writer.WriteEndObject();
        }

        var body = json.WrittenMemory.ToArray();
        List<KeyValuePair<string, string>> fields =
        [
            new("Content-Type", "application/json;charset=UTF-8"),
            new("Content-Length", body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("Cache-Control", "no-store"),
            new("Pragma", "no-cache"),
        ];
        if (challenges)
        {
            fields.Add(new("WWW-Authenticate", "Basic realm=\"oauth2\""));
        }

        return new HttpAnswer(
            status,
            fields,
            new HttpAnswerBody.Bytes(body),
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }
}
