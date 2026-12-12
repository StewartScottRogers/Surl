using Surl.Http3;
using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Judges a request in ADR-0216 decision 3's order, which lets an unauthenticated peer learn as little as possible:
/// (1) a <c>:scheme</c> other than <c>https</c> or no <c>:authority</c> is <c>400</c>; (2) the login; (3) a path outside
/// both templates is <c>404</c>, a <c>connect-udp</c> path whose variable does not parse <c>400</c>, and a method other than
/// <c>CONNECT</c> on a path of the templates <c>405</c> with <c>allow: CONNECT</c>. Steps 4 (the fault plan, BL-2796) and 5
/// (opening the flow) belong to the handler.
/// </summary>
/// <param name="authentication">Judges the login.</param>
/// <param name="pathPrefix">The listen URL's path, under which both templates are served.</param>
internal sealed class MasqueRequestJudge(MasqueProxyAuthentication authentication, string pathPrefix)
{
    /// <summary>Judges <paramref name="head"/>.</summary>
    /// <param name="head">The request's head.</param>
    /// <param name="isConnectUdp">Whether it is an extended <c>CONNECT</c> with <c>:protocol</c> <c>connect-udp</c>, the only request that may open a tunnel.</param>
    /// <param name="cancellationToken">Cancelled when the connection ends.</param>
    /// <returns>The verdict.</returns>
    public async Task<MasqueRequestVerdict> JudgeAsync(Http3RequestHead head, bool isConnectUdp, CancellationToken cancellationToken)
    {
        if (!string.Equals(head.Scheme, "https", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(head.Authority))
        {
            return new(MasqueProxyStatus.Plain(MasqueStatuses.BadRequest), MasquePathClass.Outside);
        }

        if (await authentication.JudgeAsync(head, cancellationToken) is { } loginRefusal)
        {
            return new(loginRefusal, MasquePathClass.Outside);
        }

        var path = MasqueUriTemplates.Classify(head.Target, pathPrefix);
        return new(RefuseByPath(path, isConnectUdp), path);
    }

    private static QpackFieldLine[]? RefuseByPath(MasquePathClass path, bool isConnectUdp)
    {
        if (path.Kind == MasquePathKind.OutsideTemplates)
        {
            return MasqueProxyStatus.Refusal(MasqueStatuses.NotFound, MasqueProxyStatus.HttpRequestError);
        }

        if (path.Kind == MasquePathKind.MalformedUdpVariable || (path.Kind == MasquePathKind.IpTemplate && isConnectUdp))
        {
            return MasqueProxyStatus.Refusal(MasqueStatuses.BadRequest, MasqueProxyStatus.HttpRequestError);
        }

        return isConnectUdp ? null : MasqueProxyStatus.MethodNotAllowed();
    }
}
