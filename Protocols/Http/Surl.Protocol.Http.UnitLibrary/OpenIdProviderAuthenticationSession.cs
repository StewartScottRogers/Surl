using System.Text;
using Surl.OpenIdProvider;
using Surl.Protocol.Abstractions;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// Judges <c>Authorization: Bearer &lt;token&gt;</c> first by the OpenID provider, and every other request, and a token the
/// provider does not honour, by the connection's own session as before (ADR-0211, decision 2). A live token is a login: it
/// publishes one <see cref="LoginJudgedEvent"/> with mechanism <c>bearer-oauth2</c>, the principal's name as account and never
/// the token, and a <c>refuse-login</c> rule still refuses it. A token the book knows is expired or revoked, on a request the
/// session then challenges, is answered with <c>Bearer error="invalid_token"</c> (RFC 6750 section 3.1).
/// </summary>
/// <param name="inner">The connection's own authentication session.</param>
/// <param name="provider">The provider whose tokens are accepted.</param>
/// <param name="context">The exchange: its id, listen URL, fault plan and event stream.</param>
internal sealed class OpenIdProviderAuthenticationSession(IHttpAuthenticationSession inner, OpenIdProviderHost provider, ExchangeContext context) : IHttpAuthenticationSession
{
    internal const string Mechanism = "bearer-oauth2";
    internal const string InvalidTokenChallenge = "Bearer realm=\"surl\", error=\"invalid_token\"";

    private const string BearerPrefix = "Bearer ";

    /// <inheritdoc/>
    public async ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken)
    {
        var token = ReadBearerToken(request);
        if (token is null)
        {
            return await inner.JudgeAsync(request, cancellationToken);
        }

        if (provider.TryAcceptToken(token, out var principal))
        {
            return await JudgeLiveTokenAsync(principal!, cancellationToken);
        }

        var verdict = await inner.JudgeAsync(request, cancellationToken);

        return verdict.Outcome == HttpAuthenticationOutcome.Challenge && provider.IsExpiredOrRevoked(token)
            ? verdict with { WwwAuthenticateValues = [InvalidTokenChallenge] }
            : verdict;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> CreateChallenges() => inner.CreateChallenges();

    private static byte[]? ReadBearerToken(HttpAuthenticationRequest request)
    {
        var field = request.Fields.FirstOrDefault(field => string.Equals(field.Key, "Authorization", StringComparison.OrdinalIgnoreCase));
        var value = field.Value;

        return value is not null && value.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
            ? Encoding.Latin1.GetBytes(value[BearerPrefix.Length..].Trim())
            : null;
    }

    private async ValueTask<HttpAuthenticationVerdict> JudgeLiveTokenAsync(OAuth2Principal principal, CancellationToken cancellationToken)
    {
        var point = new FaultPoint(FaultStage.Login)
        {
            Scheme = context.Scheme,
            Account = principal.Name,
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
        };
        var rule = await context.Faults.FindAsync(point, cancellationToken);
        var isRefusedByFault = rule is { Kind: FaultKind.RefuseLogin };
        if (isRefusedByFault)
        {
            context.Events.Publish(new FaultAppliedEvent(rule!.Id, rule.Kind, FaultStage.Login, context.ExchangeId, principal.Name));
        }

        context.Events.Publish(new LoginJudgedEvent(context.ExchangeId, context.Scheme, principal.Name, Mechanism, !isRefusedByFault, isRefusedByFault));
        var login = new CheckedLogin(Mechanism, principal.Name, !isRefusedByFault);

        return isRefusedByFault
            ? new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, inner.CreateChallenges(), null, login)
            : new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], principal.Name, login);
    }
}
