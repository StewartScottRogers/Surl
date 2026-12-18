using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Says which listener of an upstream test case's server halves could not bind: the engine reports only
/// <c>BindFailed</c>, which names neither the scheme, the transport nor the port (BL-2918).
/// </summary>
internal static class UpstreamTestCaseBindFailureDescription
{
    /// <summary>
    /// Describes the listener <paramref name="exception"/> failed to bind: its scheme, transport, address and port,
    /// why the bind failed, and the socket error behind it.
    /// </summary>
    /// <param name="exception">The bind failure the listener factory threw.</param>
    /// <param name="isDatagram">Whether the listener was a datagram listener.</param>
    public static string Describe(ListenerBindException exception, bool isDatagram)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var transport = isDatagram ? "UDP" : exception.ListenUrl.UnixSocket is not null ? "Unix socket" : "TCP";
        var address = exception.ListenUrl.UnixSocket is { } unixSocket
            ? unixSocket.Name
            : exception.EndPoint is IPEndPoint ipEndPoint
                ? ipEndPoint.ToString()
                : $"{exception.ListenUrl.Host}:{exception.ListenUrl.Port}";
        var cause = exception.InnerException is null ? string.Empty : $" ({exception.InnerException.Message})";

        return $"The {exception.ListenUrl.Scheme} listener over {transport} on {address} could not bind: {exception.Failure}{cause}.";
    }
}
