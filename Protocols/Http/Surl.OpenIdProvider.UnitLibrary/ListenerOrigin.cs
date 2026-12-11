using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.OpenIdProvider;

/// <summary>
/// The origin of the listener an exchange arrived on, which the provider publishes as its issuer when none is chosen
/// (ADR-0211, decision 7).
/// </summary>
public static class ListenerOrigin
{
    /// <summary>
    /// Names the listener's origin: the listen URL's scheme and the connection's local endpoint, never the request's <c>Host</c>.
    /// </summary>
    /// <param name="context">The exchange.</param>
    /// <returns><c>scheme://address:port</c> (an IPv6 address in brackets); for a local endpoint that is no IP endpoint, the listen URL's host and port.</returns>
    public static string Of(ExchangeContext context)
    {
        var authority = context.LocalEndPoint is IPEndPoint local
            ? local.ToString()
            : $"{context.ListenUrl.Host}:{context.ListenUrl.BoundPort ?? context.ListenUrl.Port}";

        return $"{context.Scheme}://{authority}";
    }
}
