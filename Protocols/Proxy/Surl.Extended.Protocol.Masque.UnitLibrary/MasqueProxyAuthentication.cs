using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Judges a request's <c>Proxy-Authorization</c> through the connection's <see cref="IHttpAuthenticationSession"/>
/// (ADR-0216 decision 3, "The login"; ADR-0088 decision 5): the same account set as the HTTP proxy, the credentials
/// read as <c>Authorization</c> and the request's <c>:authority</c> as the Digest <c>uri</c>.
/// </summary>
/// <remarks>
/// A request stream is a whole exchange, so only mechanisms that finish on one stream are offered: credentials naming
/// NTLM or Negotiate are never judged and are answered <c>407</c> with the challenges the request earns without them,
/// and no answer offers either scheme. The refusal never names the account or the cause.
/// </remarks>
/// <param name="authentication">The connection's authentication session.</param>
/// <param name="exchangeToken">
/// The exchange's cancellation, which every login is judged with: closing the connection must not cut a failed
/// login's refusal delay short, or passwords could be guessed faster.
/// </param>
internal sealed class MasqueProxyAuthentication(IHttpAuthenticationSession authentication, CancellationToken exchangeToken)
{
    private const string AuthorizationField = "authorization";
    private const string ProxyAuthorizationField = "proxy-authorization";

    /// <summary>Judges the login of <paramref name="head"/>.</summary>
    /// <param name="head">The request's head.</param>
    /// <param name="cancellationToken">Cancelled when the connection ends.</param>
    /// <returns>The refusal's fields, or none when the request proceeds, and the account that logged in.</returns>
    public async Task<MasqueLoginVerdict> JudgeAsync(Http3RequestHead head, CancellationToken cancellationToken)
    {
        var credentials = head.Fields.Where(field => field.Key == ProxyAuthorizationField).Select(field => field.Value).ToList();
        var isConnectionBound = credentials.Any(IsConnectionBoundScheme);
        KeyValuePair<string, string>[] fields =
        [
            .. head.Fields.Where(field => field.Key != AuthorizationField && field.Key != ProxyAuthorizationField),
            .. credentials.Where(_ => !isConnectionBound).Select(value => new KeyValuePair<string, string>(AuthorizationField, value)),
        ];
        var verdict = await authentication.JudgeAsync(new HttpAuthenticationRequest("CONNECT", head.Authority ?? string.Empty, IsWrite: true, fields), exchangeToken);
        // A connection that ended meanwhile gets no answer.
        cancellationToken.ThrowIfCancellationRequested();
        if (!isConnectionBound && verdict.Outcome == HttpAuthenticationOutcome.Proceed)
        {
            return new MasqueLoginVerdict(null, verdict.AccountName);
        }

        if (!isConnectionBound && verdict.Outcome == HttpAuthenticationOutcome.Forbidden)
        {
            return new MasqueLoginVerdict(MasqueProxyStatus.Plain(MasqueStatuses.Forbidden), null);
        }

        return new MasqueLoginVerdict([.. MasqueProxyStatus.Plain(MasqueStatuses.ProxyAuthenticationRequired), .. verdict.WwwAuthenticateValues.Where(value => !IsConnectionBoundScheme(value)).Select(value => new QpackFieldLine("proxy-authenticate", value))], null);
    }

    // Whether a credentials or challenge value's auth-scheme (RFC 9110 section 11.1) is NTLM or Negotiate.
    private static bool IsConnectionBoundScheme(string value)
    {
        var scheme = value.Split(' ', 2)[0];
        return scheme.Equals("NTLM", StringComparison.OrdinalIgnoreCase) || scheme.Equals("Negotiate", StringComparison.OrdinalIgnoreCase);
    }
}
