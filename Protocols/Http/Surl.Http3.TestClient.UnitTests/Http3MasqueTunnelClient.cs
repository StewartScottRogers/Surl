using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// The client side of CONNECT-UDP (RFC 9298, RFC 9297) over an <see cref="Http3TestQuicClient"/> that reaches a MASQUE
/// proxy, and a second <see cref="Http3TestQuicClient"/> nested inside the tunnel (BL-2801): the inner client's datagrams
/// leave as <c>DATAGRAM</c> capsules on the request stream, and what the origin sends back is read from the proxy's
/// QUIC <c>DATAGRAM</c> frames and from capsules on the response, then handed to the inner client.
/// </summary>
/// <remarks>
/// The origin is whatever answers the proxy's UDP flow: a real HTTP/3 server on a loopback socket, or a test's own.
/// </remarks>
public sealed class Http3MasqueTunnelClient : IDisposable
{
    private const string RecordedParametersAfterSourceConnectionId =
        "0504800080000604800080000704be8000000404be800000080480040000090480040000" + "110800000001" + "00000001";

    private int datagramsRead;
    private int capsuleBytesRead;

    /// <summary>Creates the outer client, which offers DATAGRAM frames of up to 1024 bytes, and the inner one.</summary>
    public Http3MasqueTunnelClient()
    {
        Outer = new Http3TestQuicClient(ClientOfferingDatagramFrames);
        Inner = new Http3TestQuicClient();
        Inner.Tunnel = SendThroughTunnel;
    }

    /// <summary>The client of the MASQUE proxy; its <see cref="Http3TestQuicClient.Flow"/> is what the proxy serves.</summary>
    public Http3TestQuicClient Outer { get; }

    /// <summary>The client inside the tunnel.</summary>
    public Http3TestQuicClient Inner { get; }

    /// <summary>Completes the outer handshake and opens its control stream with SETTINGS_ENABLE_CONNECT_PROTOCOL and SETTINGS_H3_DATAGRAM.</summary>
    public Task OpenOuterAsync(CancellationToken cancellationToken) =>
        Outer.OpenAsync(cancellationToken, Http3TestQuicClient.Frame(Http3FrameType.Settings, Convert.FromHexString("0801" + "3301")));

    /// <summary>Sends an extended CONNECT for <c>connect-udp</c> to <paramref name="host"/> and <paramref name="port"/> and waits for the answer.</summary>
    public async Task<Http3TestResponse> ConnectUdpAsync(string host, int port, CancellationToken cancellationToken)
    {
        var path = FormattableString.Invariant($"/.well-known/masque/udp/{host}/{port}/");
        Outer.Send(0, Outer.Headers(
            (":method", "CONNECT"), (":protocol", "connect-udp"), (":scheme", "https"), (":authority", "127.0.0.1:18050"), (":path", path)));
        await Outer.UntilAsync(() => Outer.StreamSent(0).Data.Length > 0 || Outer.ResetCode(0) is not null, cancellationToken);
        return Outer.Response(0);
    }

    /// <summary>Sends the inner client's recorded Initial datagrams through the tunnel.</summary>
    public void SendInnerInitials()
    {
        foreach (var initial in Inner.Quic.InitialDatagrams)
        {
            SendThroughTunnel(initial);
        }
    }

    /// <summary>
    /// Reads what the proxy sends until <paramref name="condition"/> holds, acknowledging every new packet so the
    /// credit and the congestion window open, and handing what came out of the tunnel to the inner client.
    /// </summary>
    public Task PumpUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        var acknowledged = 0;
        return Outer.UntilAsync(
            () =>
            {
                var received = Outer.Quic.PacketNumbersReceived[QuicPacketType.OneRtt].Count;
                if (received > acknowledged)
                {
                    acknowledged = received;
                    Outer.Flow.DeliverFromClient(Outer.Quic.SealOneRtt(Outer.Quic.AckFrame(QuicPacketType.OneRtt)));
                }

                HandInnerWhatCameOutOfTheTunnel();
                return condition();
            },
            cancellationToken);
    }

    /// <summary>
    /// Runs the inner client's handshake against the origin through the tunnel and opens its HTTP/3 control and QPACK streams.
    /// </summary>
    public async Task OpenInnerAsync(CancellationToken cancellationToken)
    {
        SendInnerInitials();
        await PumpUntilAsync(() => Inner.Quic.ClientFinished is not null, cancellationToken);
        await Inner.OpenAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Inner.Dispose();
        Outer.Dispose();
    }

    // One HTTP Datagram of context ID 0 and the datagram as its payload, as a DATAGRAM capsule on the request stream
    // (a QUIC datagram is far larger than the 1024 bytes of DATAGRAM frame the outer client offered), cut into packets.
    private void SendThroughTunnel(ReadOnlyMemory<byte> datagram)
    {
        byte[] value = [0x00, .. datagram.ToArray()];
        byte[] capsule = [0x00, .. QuicVariableLengthInteger.Encode((ulong)value.Length), .. value];
        foreach (var piece in Http3TestQuicClient.Frame(Http3FrameType.Data, capsule).Chunk(1000))
        {
            Outer.Send(0, piece);
        }
    }

    private void HandInnerWhatCameOutOfTheTunnel()
    {
        var datagrams = Outer.OneRttFrames<QuicDatagramFrame>().Select(frame => frame.Data.ToArray()).ToList();
        for (; datagramsRead < datagrams.Count; datagramsRead++)
        {
            // The quarter stream ID and the context ID are one byte each for stream 0 and context 0.
            Inner.Quic.Receive([datagrams[datagramsRead][2..]]);
        }

        var body = Outer.Response(0).Body.ToArray();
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
            Inner.Quic.Receive([rest.Slice(valueStart + 1, (int)length - 1).ToArray()]);
            capsuleBytesRead += valueStart + (int)length;
        }
    }

    // The outer client's ClientHello with transport parameters that include max_datagram_frame_size 1024 (RFC 9221 section 3).
    private static Func<byte[], byte[]> ClientOfferingDatagramFrames
    {
        get
        {
            const string before = "0504800080000604800080000704be8000000404be800000080480040000";
            var toHexFull = before + "090480040000" + "20024400";
            var fillerValueLength = (RecordedParametersAfterSourceConnectionId.Length / 2) - (toHexFull.Length / 2) - 2;
            var from = Convert.FromHexString(RecordedParametersAfterSourceConnectionId);
            var to = Convert.FromHexString(toHexFull + "1b" + fillerValueLength.ToString("x2", System.Globalization.CultureInfo.InvariantCulture) + new string('0', fillerValueLength * 2));
            return hello =>
            {
                var index = hello.AsSpan().IndexOf(from);
                Assert.IsGreaterThanOrEqualTo(0, index, "The ClientHello does not hold the recorded parameters.");
                var copy = hello.ToArray();
                to.CopyTo(copy, index);
                return copy;
            };
        }
    }
}
