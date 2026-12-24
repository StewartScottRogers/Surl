using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IAuthenticationPolicy"/> and its <see cref="IHttpAuthenticationSession"/> for one account, <c>user</c> with
/// Basic <c>user:pass</c>, reading <c>authorization</c> as surl's own session does: the account's credentials proceed,
/// <see cref="ForbiddenAuthorization"/> is forbidden, other credentials and a request without any are challenged for Basic and
/// NTLM, and a request without any proceeds with <paramref name="allowAnonymous"/>. It records every request judged.
/// </summary>
/// <param name="allowAnonymous">Whether a request without credentials proceeds.</param>
internal sealed class UnitTestScriptedAuthentication(bool allowAnonymous = false) : IAuthenticationPolicy, IHttpAuthenticationSession
{
    /// <summary>The <c>authorization</c> value of the one account.</summary>
    public const string GoodAuthorization = "Basic dXNlcjpwYXNz";

    /// <summary>An <c>authorization</c> value refused with no challenge to offer, which surl's session answers as forbidden.</summary>
    public const string ForbiddenAuthorization = "Basic Zm9yYmlkOmRlbg==";

    /// <summary>The challenges a refused request earns.</summary>
    public static readonly string[] Challenges = ["Basic realm=\"surl\"", "NTLM", "Negotiate"];

    /// <summary>The requests judged, in order.</summary>
    public List<HttpAuthenticationRequest> Requests { get; } = [];

    public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The proxy judges HTTP requests only.");

    public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => this;

    /// <summary>Whether the verdict is given after a yield, as a policy that asks a directory or waits out a refusal delay gives it, not at once.</summary>
    public bool CompletesAsynchronously { get; init; }

    public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
    {
        if (CompletesAsynchronously)
        {
            await Task.Yield();
        }

        lock (Requests)
        {
            Requests.Add(request);
        }

        var authorization = request.Fields.FirstOrDefault(field => field.Key == "authorization").Value;
        var verdict = authorization switch
        {
            GoodAuthorization => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "user"),
            null when allowAnonymous => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null),
            ForbiddenAuthorization => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Forbidden, [], null),
            _ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, Challenges, null),
        };
        return verdict;
    }
}
