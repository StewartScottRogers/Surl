using System.Globalization;
using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// The device authorization endpoint (RFC 8628 sections 3.1 and 3.2; ADR-0211, decision 5), at <see cref="DevicePath"/>. A
/// <c>POST</c> from a client gets a device code and a user code; a <c>GET</c> of the same path, the verification URI, gets a fixed
/// note, because nobody approves through a page: a test approves with the <c>approve_device</c> store operation.
/// </summary>
/// <param name="clients">The clients that may ask; a public client asks with <c>client_id</c> alone.</param>
/// <param name="devices">The book the device codes are issued into.</param>
public sealed class OAuth2DeviceAuthorizationEndpoint(OAuth2ClientBook clients, OAuth2DeviceCodeBook devices)
{
    /// <summary>
    /// The endpoint's path and the verification URI's path (ADR-0211, decision 3: fixed).
    /// </summary>
    public const string DevicePath = "/oauth2/device";

    /// <summary>
    /// What a <c>GET</c> of the verification URI answers.
    /// </summary>
    public const string VerificationNote = "This server approves a device code through its oauth2 store operation approve_device, not through a page.\n";

    private readonly OAuth2ClientAuthenticator authenticator = new(clients);

    /// <summary>
    /// Gets the device codes issued, which the <c>oauth2</c> store lists, approves and denies.
    /// </summary>
    public OAuth2DeviceCodeBook Devices => devices;

    /// <summary>
    /// Answers a request made to <see cref="DevicePath"/>.
    /// </summary>
    /// <param name="request">The request, whichever HTTP version carried it.</param>
    /// <param name="cancellationToken">Cuts the body read off.</param>
    /// <param name="issuer">The issuer the verification URI is made from; <c>503</c> when it is not known yet.</param>
    /// <param name="exchangeId">The exchange of the request, which each book change names; <see langword="null"/> when none is given.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken, string? issuer, long? exchangeId = null)
    {
        if (request.Method == "GET")
        {
            return Note(request);
        }

        if (request.Method != "POST")
        {
            return Plain(request, HttpStatus.MethodNotAllowed, [new("Allow", "GET, POST")]);
        }

        var read = await OAuth2FormRequest.ReadAsync(request, cancellationToken);
        if (read is null)
        {
            return OAuth2Answers.Error(request, OAuth2Error.InvalidRequest, challenges: false);
        }

        var clientId = authenticator.Authenticate(read.Authorization, read.Form, allowPublic: true);
        if (clientId is null)
        {
            return OAuth2Answers.Error(request, OAuth2Error.InvalidClient, challenges: read.Authorization is not null);
        }

        var scope = read.Form.GetValueOrDefault("scope");
        if (scope is not null && !OAuth2Scope.IsValid(scope))
        {
            return OAuth2Answers.Error(request, OAuth2Error.InvalidScope, challenges: false);
        }

        return issuer is null ? Plain(request, HttpStatus.ServiceUnavailable, []) : Issue(request, clientId, scope, issuer, exchangeId);
    }

    private HttpAnswer Issue(HttpRequest request, string clientId, string? scope, string issuer, long? exchangeId)
    {
        var issued = devices.Issue(clientId, scope, exchangeId);

        return OAuth2Answers.Json(request, HttpStatus.Ok, challenges: false, writer =>
        {
            writer.WriteString("device_code", issued.DeviceCode);
            writer.WriteString("user_code", issued.UserCode);
            writer.WriteString("verification_uri", issuer + DevicePath);
            writer.WriteNumber("expires_in", issued.ExpiresInSeconds);
            writer.WriteNumber("interval", issued.IntervalSeconds);
        });
    }

    private static HttpAnswer Note(HttpRequest request)
    {
        var body = Encoding.UTF8.GetBytes(VerificationNote);

        return new HttpAnswer(
            HttpStatus.Ok,
            [
                new("Content-Type", "text/plain; charset=utf-8"),
                new("Cache-Control", "no-store"),
                new("Content-Length", body.Length.ToString(CultureInfo.InvariantCulture)),
            ],
            new HttpAnswerBody.Bytes(body),
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
    }

    private static HttpAnswer Plain(HttpRequest request, HttpStatus status, List<KeyValuePair<string, string>> fields) =>
        new(
            status,
            [.. fields, new("Cache-Control", "no-store"), new("Content-Length", "0")],
            HttpAnswerBody.None,
            IsRefusal: false,
            LeavesRequestBodyUnread: request.Body.IsAnnounced);
}
