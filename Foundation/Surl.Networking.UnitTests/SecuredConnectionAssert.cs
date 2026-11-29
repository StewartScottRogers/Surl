using System.Net.Security;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// Shows that a connection upgraded to TLS and its <see cref="SslStream"/> client still carry
/// bytes both ways, so the handshake lost and repeated none.
/// </summary>
internal static class SecuredConnectionAssert
{
    /// <summary>
    /// Far longer than any wait in these tests takes on a loaded machine; a test that reaches it
    /// fails instead of hanging.
    /// </summary>
    public static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(30);

    public static Task ExchangesBytesBothWaysAsync(IConnection connection, SslStream client, CancellationToken cancellationToken) =>
        ExchangeAsync(connection, client, cancellationToken).WaitAsync(HangGuard, cancellationToken);

    private static async Task ExchangeAsync(IConnection connection, SslStream client, CancellationToken cancellationToken)
    {
        await client.WriteAsync("PING\r\n"u8.ToArray(), cancellationToken);
        var request = new byte[6];
        var received = 0;

        while (received < request.Length)
        {
            var count = await connection.ReadAsync(request.AsMemory(received), cancellationToken);
            Assert.AreNotEqual(0, count, "The connection ended before the client's bytes arrived.");
            received += count;
        }

        await connection.WriteAsync("PONG\r\n"u8.ToArray(), cancellationToken);
        var reply = new byte[6];
        await client.ReadExactlyAsync(reply, cancellationToken);

        Assert.AreEqual("PING\r\n", Encoding.ASCII.GetString(request));
        Assert.AreEqual("PONG\r\n", Encoding.ASCII.GetString(reply));
    }
}
