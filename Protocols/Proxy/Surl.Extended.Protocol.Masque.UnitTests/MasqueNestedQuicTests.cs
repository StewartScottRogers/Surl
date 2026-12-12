using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// A second QUIC connection inside a CONNECT-UDP tunnel (BL-2894): the shared test client's Initials, handshake
/// flight and Finished all travel as HTTP Datagrams through <see cref="MasqueApplicationProtocol"/> to its UDP origin,
/// where a QUIC server answers them, and the answers travel back the same way.
/// </summary>
[TestClass]
public sealed class MasqueNestedQuicTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task Datagram_ASecondQuicConnection_CompletesItsHandshakeInsideTheTunnel()
    {
        using var outer = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var server = await UnitTestMasque.StartAsync(outer, Token);
        var connect = await UnitTestMasque.ConnectAsync(outer, Token);
        Assert.AreEqual("200", connect.Status);
        var origin = server.Origin.Flows.Single();
        using var inner = new Http3TestQuicClient();
        inner.Tunnel = datagram => SendThroughTunnel(outer, datagram);
        var initials = inner.Quic.InitialDatagrams;
        var tunnelEnd = new TunnelEnd(outer, origin, inner);
        foreach (var initial in initials)
        {
            inner.Tunnel(initial);
        }

        await UnitTestMasque.AcknowledgeUntilAsync(outer, () => tunnelEnd.StartServerOnceTheInitialsArrive(initials.Count, Token), Token);
        await UnitTestMasque.AcknowledgeUntilAsync(outer, () => tunnelEnd.Pump() && inner.Quic.ClientFinished is not null, Token);
        await inner.CompleteHandshakeAsync(Token);
        await UnitTestMasque.AcknowledgeUntilAsync(outer, () => tunnelEnd.Pump() && inner.ApplicationConnection is not null, Token);

        Assert.IsNotNull(inner.ApplicationConnection, "The inner server completed the handshake and handed its application the connection.");
        Assert.IsGreaterThan(initials.Count, origin.SentDatagrams.Count, "The Finished flight came after the Initials, through the tunnel.");
        Assert.IsTrue(server.Tunnels.Any(tunnel => tunnel.State == MasqueTunnelEvent.Opened));
    }

    // One HTTP Datagram of context ID 0 and the datagram as its payload, as a DATAGRAM capsule on the request stream
    // (a QUIC datagram is far larger than the 1024 bytes of DATAGRAM frame the outer client offered), cut into packets.
    private static void SendThroughTunnel(Http3TestQuicClient outer, ReadOnlyMemory<byte> datagram)
    {
        byte[] value = [0x00, .. datagram.ToArray()];
        byte[] capsule = [0x00, .. QuicVariableLengthInteger.Encode((ulong)value.Length), .. value];
        foreach (var piece in Http3TestQuicClient.Frame(Http3FrameType.Data, capsule).Chunk(1000))
        {
            outer.Send(0, piece);
        }
    }

    /// <summary>The far end of the tunnel: the UDP origin's flow, a QUIC server on it, and the way back to the inner client.</summary>
    private sealed class TunnelEnd(Http3TestQuicClient outer, InMemoryUdpOriginFlow origin, Http3TestQuicClient inner)
    {
        private InMemoryDatagramFlow? serverFlow;
        private int deliveredToServer;
        private int sentBack;
        private int datagramsRead;
        private int capsuleBytesRead;

        /// <summary>Starts the inner QUIC server on the datagrams that came out of the tunnel, once all of the Initials have.</summary>
        public bool StartServerOnceTheInitialsArrive(int initialCount, CancellationToken cancellationToken)
        {
            var arrived = origin.SentDatagrams;
            if (arrived.Count < initialCount)
            {
                return false;
            }

            serverFlow = new InMemoryDatagramFlow(arrived[0], arrived.Skip(1).Select(datagram => (ReadOnlyMemory<byte>)datagram));
            deliveredToServer = arrived.Count;
            _ = inner.Serve(new WaitingApplication(), TimeProvider.System, cancellationToken, serverFlow: serverFlow);
            return true;
        }

        /// <summary>Carries what came out of the tunnel to the server and what the server sent back into it; always false, so it reads as a condition.</summary>
        public bool Pump()
        {
            var arrived = origin.SentDatagrams;
            for (; deliveredToServer < arrived.Count; deliveredToServer++)
            {
                serverFlow!.DeliverFromClient(arrived[deliveredToServer]);
            }

            var replies = serverFlow!.SentDatagrams;
            for (; sentBack < replies.Count; sentBack++)
            {
                origin.DeliverFromOrigin(replies[sentBack]);
            }

            var datagrams = UnitTestMasque.SentDatagramsHex(outer);
            for (; datagramsRead < datagrams.Count; datagramsRead++)
            {
                inner.Quic.Receive([Convert.FromHexString(datagrams[datagramsRead][4..])]);
            }

            ReadCapsules();
            return true;
        }

        private void ReadCapsules()
        {
            var body = outer.Response(0).Body.ToArray();
            while (capsuleBytesRead < body.Length)
            {
                var rest = body.AsSpan(capsuleBytesRead);
                if (!QuicVariableLengthInteger.TryRead(rest, out var type, out var typeLength)
                    || !QuicVariableLengthInteger.TryRead(rest[typeLength..], out var length, out var lengthLength)
                    || (ulong)rest.Length - (ulong)(typeLength + lengthLength) < length)
                {
                    return;
                }

                var valueStart = typeLength + lengthLength;
                Assert.AreEqual(0UL, type, "Only DATAGRAM capsules come back.");
                Assert.AreEqual((byte)0, rest[valueStart], "Context ID 0.");
                inner.Quic.Receive([rest.Slice(valueStart + 1, (int)length - 1).ToArray()]);
                capsuleBytesRead += valueStart + (int)length;
            }
        }
    }

    private sealed class WaitingApplication : IQuicApplicationProtocol
    {
        public async Task ServeAsync(QuicApplicationConnection connection, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }
}
