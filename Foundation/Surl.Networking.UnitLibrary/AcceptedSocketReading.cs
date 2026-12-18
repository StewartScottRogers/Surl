using System.Net;
using System.Net.Sockets;

namespace Surl.Networking;

/// <summary>
/// The calls a listener makes on a socket it has just accepted, whose client may already be gone. Each takes the
/// socket call as a delegate, so a fast test can make it throw the <see cref="SocketException"/> a vanished client
/// causes, on every platform (BL-2947); the real callers pass the real socket call.
/// </summary>
internal static class AcceptedSocketReading
{
    /// <summary>
    /// Runs <paramref name="read"/> on an accepted socket; when it throws <see cref="SocketException"/> (the client
    /// reset before the call) the socket is disposed and the failure is an <see cref="AcceptedSocketLostException"/> (ADR-0022).
    /// </summary>
    /// <typeparam name="TDescription">What the read produces.</typeparam>
    /// <param name="accepted">The accepted socket.</param>
    /// <param name="read">The socket calls that need the client to still be there.</param>
    /// <returns>What <paramref name="read"/> returned.</returns>
    /// <exception cref="AcceptedSocketLostException">The client was gone; the socket is already released.</exception>
    internal static TDescription ReadOrReleaseLost<TDescription>(Socket accepted, Func<Socket, TDescription> read)
    {
        try
        {
            return read(accepted);
        }
        catch (SocketException exception)
        {
            accepted.Dispose();
            throw new AcceptedSocketLostException(exception);
        }
    }

    /// <summary>
    /// Reads the remote end point of an accepted socket; a client gone before it could be read gives null.
    /// </summary>
    /// <param name="accepted">The accepted socket.</param>
    /// <param name="readRemoteEndPoint">The real read, <c>Socket.RemoteEndPoint</c>.</param>
    /// <returns>The remote end point, or null when the system refused the read with a <see cref="SocketException"/>.</returns>
    internal static EndPoint? RemoteEndPointOrNull(Socket accepted, Func<Socket, EndPoint?> readRemoteEndPoint)
    {
        try
        {
            return readRemoteEndPoint(accepted);
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>
    /// Runs <paramref name="socketCall"/>, ignoring the <see cref="SocketException"/> of a connection that is already gone.
    /// </summary>
    /// <param name="socketCall">The call to make.</param>
    internal static void IgnoreGoneConnection(Action socketCall)
    {
        try
        {
            socketCall();
        }
        catch (SocketException)
        {
            // The connection is already gone; whatever the caller does next is all that is left.
        }
    }
}
