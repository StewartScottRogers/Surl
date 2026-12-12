using System.Globalization;
using Surl.Protocol.Abstractions;
using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// The answers the proxy writes on a refusal (ADR-0216 decision 3): a status and, for a refusal after the login,
/// <c>proxy-status: surl; error=&lt;type&gt;</c> (RFC 9209 section 2), never a body, an exception message, a resolved
/// address or a version (NFR-019).
/// </summary>
internal static class MasqueProxyStatus
{
    /// <summary>The proxy's name in <c>Proxy-Status</c>, fixed so a test cannot tell versions apart.</summary>
    public const string ProxyName = "surl";

    /// <summary>The error type of a request the proxy cannot serve as made (RFC 9209 section 2.3.1).</summary>
    public const string HttpRequestError = "http_request_error";

    /// <summary>The error type of a name that does not resolve.</summary>
    public const string DestinationNotFound = "destination_not_found";

    /// <summary>The error type of a destination the allowed-target rule refuses.</summary>
    public const string DestinationIpProhibited = "destination_ip_prohibited";

    /// <summary>The error type of a destination that cannot be reached.</summary>
    public const string DestinationIpUnroutable = "destination_ip_unroutable";

    /// <summary>The error type of a flow that was not opened in time.</summary>
    public const string ConnectionTimeout = "connection_timeout";

    /// <summary>The fields of an answer with only a status: the first two steps of the judgement carry no <c>proxy-status</c>.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The field lines.</returns>
    public static QpackFieldLine[] Plain(int status) => [new(":status", Status(status))];

    /// <summary>The fields of a refusal that names its error type.</summary>
    /// <param name="status">The status.</param>
    /// <param name="errorType">One of this class's error types.</param>
    /// <returns>The field lines.</returns>
    public static QpackFieldLine[] Refusal(int status, string errorType) =>
        [new(":status", Status(status)), new("proxy-status", $"{ProxyName}; error={errorType}")];

    /// <summary>The fields of a <c>405</c>, with <c>allow: CONNECT</c> (RFC 9110 section 15.5.6).</summary>
    /// <returns>The field lines.</returns>
    public static QpackFieldLine[] MethodNotAllowed() =>
        [new(":status", Status(MasqueStatuses.MethodNotAllowed)), new("allow", "CONNECT"), new("proxy-status", $"{ProxyName}; error={HttpRequestError}")];

    /// <summary>The refusal for a flow that could not be opened (ADR-0216 decision 3, step 5).</summary>
    /// <param name="failure">Why the seam failed.</param>
    /// <returns>The field lines: <c>403</c> for a prohibited destination, <c>504</c> for a timeout, <c>502</c> otherwise.</returns>
    public static QpackFieldLine[] ForFailure(OriginConnectionFailure failure) => failure switch
    {
        OriginConnectionFailure.NotAllowed => Refusal(MasqueStatuses.Forbidden, DestinationIpProhibited),
        OriginConnectionFailure.HostNotFound => Refusal(MasqueStatuses.BadGateway, DestinationNotFound),
        OriginConnectionFailure.TimedOut => Refusal(MasqueStatuses.GatewayTimeout, ConnectionTimeout),
        _ => Refusal(MasqueStatuses.BadGateway, DestinationIpUnroutable),
    };

    private static string Status(int status) => status.ToString(CultureInfo.InvariantCulture);
}
