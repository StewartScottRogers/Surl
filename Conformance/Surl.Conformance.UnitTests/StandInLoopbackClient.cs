using System.Net;
using System.Net.Sockets;

namespace Surl.Conformance;

/// <summary>
/// Sends bytes written from a protocol's specification to a server on loopback, for the recipes that need a peer
/// the pinned upstream curl cannot be: it speaks no AMQP, Kafka or MQTT 5, and its tool sends no RTSP <c>SETUP</c>.
/// </summary>
internal static class StandInLoopbackClient
{
    /// <summary>Sends <paramref name="request"/> and reads until the server closes the connection.</summary>
    /// <param name="server">The listener's bound URL.</param>
    /// <param name="request">The bytes to send, a last one that makes the server close included.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>Every byte the server sent.</returns>
    public static async Task<byte[]> ExchangeAsync(Uri server, byte[] request, CancellationToken cancellationToken)
    {
        using var client = await ConnectAsync(server, cancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(request, cancellationToken);
        return await ReadToEndAsync(stream, cancellationToken);
    }

    /// <summary>Opens a connection to <paramref name="server"/>.</summary>
    /// <param name="server">The listener's bound URL.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>The connected client.</returns>
    public static async Task<TcpClient> ConnectAsync(Uri server, CancellationToken cancellationToken)
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Parse(server.Host), server.Port, cancellationToken);
        return client;
    }

    /// <summary>Reads <paramref name="stream"/> until the peer closes it.</summary>
    /// <param name="stream">The connection.</param>
    /// <param name="cancellationToken">Gives up.</param>
    /// <returns>The bytes read.</returns>
    public static async Task<byte[]> ReadToEndAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var received = new MemoryStream();
        await stream.CopyToAsync(received, cancellationToken);
        return received.ToArray();
    }
}
