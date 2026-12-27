using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Says whether a server half's listener failed only because a port number it drew from
/// <see cref="UpstreamTestCasePortRegistry"/> is in use, held by another program, so that drawing other
/// numbers can help. No other failure is helped by another draw (BL-3062).
/// </summary>
/// <remarks>
/// Windows says "access denied", not "address in use", when the other program holds the number exclusively
/// on the wildcard address. The drawn numbers are not privileged ones, so there it means in use too.
/// </remarks>
internal static class UpstreamTestCaseDrawnPortFailure
{
    /// <summary>
    /// Whether <paramref name="exception"/> is "address in use" on a TCP or UDP port: a
    /// <see cref="SocketException"/> from a socket of the half's own, or a
    /// <see cref="ListenerBindException"/> from a listener that is not a Unix socket, whose path no draw changes.
    /// </summary>
    /// <param name="exception">What the bind failed with, or <see langword="null"/> when no listener failed to bind.</param>
    public static bool IsDrawnPortInUse(Exception? exception) => exception switch
    {
        SocketException socketException => IsInUse(socketException.SocketErrorCode),
        ListenerBindException bindException => bindException.ListenUrl.UnixSocket is null && IsInUse(bindException.Failure),
        _ => false,
    };

    private static bool IsInUse(SocketError error) =>
        error == SocketError.AddressAlreadyInUse || (error == SocketError.AccessDenied && OperatingSystem.IsWindows());

    private static bool IsInUse(ListenerBindFailure failure) =>
        failure == ListenerBindFailure.AddressInUse || (failure == ListenerBindFailure.PermissionDenied && OperatingSystem.IsWindows());
}
