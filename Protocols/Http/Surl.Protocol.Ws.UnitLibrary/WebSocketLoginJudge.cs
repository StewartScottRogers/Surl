using System.Security.Cryptography;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ws;

/// <summary>
/// Judges the login of an upgrade or an extended <c>CONNECT</c> through the connection's
/// <see cref="IHttpAuthenticationSession"/>. An opening is a read (ADR-0071 decision 3): the session never sees it as a
/// write. A login bound to the body (AWS Signature Version 4, ADR-0045) is checked against the body such a request
/// carries, none.
/// </summary>
internal sealed class WebSocketLoginJudge(IHttpAuthenticationSession authenticationSession, ExchangeContext context)
{
    /// <summary>Judges one request as an HTTP <c>GET</c> of <paramref name="target"/>.</summary>
    /// <param name="method">The request's method.</param>
    /// <param name="target">The request target.</param>
    /// <param name="fields">The request's fields.</param>
    /// <returns>The verdict, the body check's when the login is bound to the body.</returns>
    public async Task<HttpAuthenticationVerdict> JudgeAsync(string method, string target, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var request = new HttpAuthenticationRequest(method, target, false, fields.ToArray());
        var verdict = await authenticationSession.JudgeAsync(request, context.CancellationToken);
        NoteCheckedLogin(verdict);
        if (verdict.Outcome != HttpAuthenticationOutcome.Proceed || verdict.BodyCheck is null)
        {
            return verdict;
        }

        var bodyVerdict = await verdict.BodyCheck.JudgeBodyAsync(SHA256.HashData(ReadOnlySpan<byte>.Empty), context.CancellationToken);
        NoteCheckedLogin(bodyVerdict);

        return bodyVerdict;
    }

    private void NoteCheckedLogin(HttpAuthenticationVerdict verdict)
    {
        if (verdict.CheckedLogin is not null)
        {
            context.Log.Note(verdict.CheckedLogin.Note);
        }
    }
}
