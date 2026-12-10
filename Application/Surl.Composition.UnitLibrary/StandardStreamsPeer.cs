using System.Net;
using System.Net.Sockets;

namespace Surl.Composition;

/// <summary>
/// The client of an <c>mcp+stdio:</c> session as its <see cref="Surl.Protocol.Abstractions.ExchangeStartedEvent"/> names
/// it: the process on the other end of standard input and output, which has no network address.
/// </summary>
internal sealed class StandardStreamsPeer : EndPoint
{
    private StandardStreamsPeer()
    {
    }

    /// <summary>The one instance.</summary>
    public static StandardStreamsPeer Instance { get; } = new();

    /// <summary><see cref="System.Net.Sockets.AddressFamily.Unspecified"/>.</summary>
    public override AddressFamily AddressFamily => AddressFamily.Unspecified;

    /// <summary>Returns <c>standard streams</c>.</summary>
    /// <returns><c>standard streams</c>.</returns>
    public override string ToString() => "standard streams";
}
