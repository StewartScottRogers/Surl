namespace Surl.Extended.Protocol.Masque;

/// <summary>The statuses the proxy answers with (ADR-0216 decision 3).</summary>
internal static class MasqueStatuses
{
    /// <summary>The tunnel is open (RFC 9298 section 3.5).</summary>
    public const int Accepted = 200;

    /// <summary>A <c>:scheme</c> other than <c>https</c>, no <c>:authority</c>, or a malformed template variable.</summary>
    public const int BadRequest = 400;

    /// <summary>A login was refused, or the allowed-target rule refuses the destination.</summary>
    public const int Forbidden = 403;

    /// <summary>The path fits neither template.</summary>
    public const int NotFound = 404;

    /// <summary>A method other than <c>CONNECT</c> on a path of the templates.</summary>
    public const int MethodNotAllowed = 405;

    /// <summary>A login is needed and missing.</summary>
    public const int ProxyAuthenticationRequired = 407;

    /// <summary>The name does not resolve or the destination cannot be reached.</summary>
    public const int BadGateway = 502;

    /// <summary>The flow was not opened in time.</summary>
    public const int GatewayTimeout = 504;
}
