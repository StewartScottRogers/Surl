using System.Net;
using System.Net.Sockets;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The remote endpoint of a named pipe connection (ADR-0217, decision 7): the pipe the client came
/// in on. A pipe has no peer address and the client's process is never read, so code that needs an
/// IP address finds no <see cref="IPEndPoint"/>, and the exchange log names it <c>npipe:&lt;name&gt;</c>.
/// </summary>
public sealed class NamedPipePeer : EndPoint
{
    /// <summary>
    /// Creates the peer for a client that connected to the pipe <paramref name="pipeName"/>.
    /// </summary>
    /// <param name="pipeName">The pipe's name without the <c>\\.\pipe\</c> prefix.</param>
    /// <exception cref="ArgumentException"><paramref name="pipeName"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="pipeName"/> is <see langword="null"/>.</exception>
    public NamedPipePeer(string pipeName)
    {
        ArgumentException.ThrowIfNullOrEmpty(pipeName);

        PipeName = pipeName;
    }

    /// <summary>
    /// The pipe's name without the <c>\\.\pipe\</c> prefix.
    /// </summary>
    public string PipeName { get; }

    /// <summary>
    /// <see cref="AddressFamily.Unspecified"/>: a pipe has no socket address family.
    /// </summary>
    public override AddressFamily AddressFamily => AddressFamily.Unspecified;

    /// <summary>
    /// Returns <c>npipe:</c> and <see cref="PipeName"/>.
    /// </summary>
    /// <returns>The pipe the client came in on, as <c>npipe:&lt;name&gt;</c>.</returns>
    public override string ToString() => "npipe:" + PipeName;
}
