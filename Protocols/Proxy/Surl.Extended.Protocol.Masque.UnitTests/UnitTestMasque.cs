using System.Net;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Starts a <see cref="MasqueApplicationProtocol"/> on an <see cref="Http3TestQuicClient"/> and writes the client's side of
/// CONNECT-UDP from RFC 9298 and RFC 9297: the extended CONNECT, HTTP Datagrams (quarter stream ID, context ID, payload) and
/// <c>DATAGRAM</c> capsules.
/// </summary>
internal static class UnitTestMasque
{
    /// <summary>A ClientHello edit whose parameters offer DATAGRAM frames of up to 1024 bytes (RFC 9221 section 3, max_datagram_frame_size 0x20).</summary>
    public const string RecordedParametersAfterSourceConnectionId =
        "0504800080000604800080000704be8000000404be800000080480040000090480040000" + "110800000001" + "00000001";

    /// <summary>The path of a valid CONNECT-UDP to 127.0.0.1 port 5353 (RFC 9298 section 2).</summary>
    public const string UdpPath = "/.well-known/masque/udp/127.0.0.1/5353/";

    /// <summary>The client's SETTINGS: SETTINGS_ENABLE_CONNECT_PROTOCOL (0x08) = 1 and SETTINGS_H3_DATAGRAM (0x33) = 1.</summary>
    public static byte[] DatagramSettings => Http3TestQuicClient.Frame(Http3FrameType.Settings, Convert.FromHexString("0801" + "3301"));

    /// <summary>A ClientHello edit whose parameters offer DATAGRAM frames of up to 1024 bytes.</summary>
    public static Func<byte[], byte[]> ClientOfferingDatagramFrames => ReplaceParameters("090480040000" + "20024400");

    /// <summary>A ClientHello edit whose parameters say max_datagram_frame_size 0: the client takes no DATAGRAM frames.</summary>
    public static Func<byte[], byte[]> ClientRefusingDatagramFrames => ReplaceParameters("090480040000" + "200100");

    /// <summary>An extended CONNECT for <c>connect-udp</c>, written field by field so a test may break any of them.</summary>
    public static byte[] Connect(Http3TestQuicClient client, string path = UdpPath, string protocol = "connect-udp", string? scheme = "https", string? authority = "127.0.0.1:18050", params (string Name, string Value)[] extra)
    {
        List<(string Name, string Value)> fields = [(":method", "CONNECT"), (":protocol", protocol)];
        if (scheme is not null)
        {
            fields.Add((":scheme", scheme));
        }

        if (authority is not null)
        {
            fields.Add((":authority", authority));
        }

        fields.Add((":path", path));
        return client.Headers([.. fields, .. extra]);
    }

    /// <summary>Starts the server and opens the client's control stream with <paramref name="clientSettings"/> (DATAGRAM ones by default).</summary>
    public static async Task<MasqueTestServer> StartAsync(
        Http3TestQuicClient client,
        CancellationToken cancellationToken,
        IUdpOriginConnector? connector = null,
        IAuthenticationPolicy? authenticationPolicy = null,
        string pathPrefix = "",
        CancellationToken exchangeToken = default,
        UnitTestTimerRecordingClock? clock = null,
        ExchangeLimits? limits = null,
        IFaultPlan? faults = null,
        MasqueIpSettings? ipSettings = null)
    {
        var log = new RecordingExchangeLog();
        var events = new RecordingSurlEventPublisher();
        var time = clock?.Manual ?? new ManualTimeProvider(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
        var provider = (TimeProvider?)clock ?? time;
        var origin = connector as InMemoryUdpOriginConnector ?? new InMemoryUdpOriginConnector();
        var context = new ExchangeContext(
            1,
            new ListenUrl("masque", "127.0.0.1", 18050).WithBoundPort(18050),
            new IPEndPoint(IPAddress.Loopback, 18050),
            new IPEndPoint(IPAddress.Loopback, 50000),
            log,
            provider,
            exchangeToken)
        {
            Events = events,
            Limits = limits ?? ExchangeLimits.Default,
            Faults = faults ?? EmptyFaultPlan.Instance,
        };
        var protocol = new MasqueApplicationProtocol(pathPrefix, authenticationPolicy ?? new AnonymousAuthenticationPolicy(), connector ?? origin, context, ipSettings);
        _ = client.Serve(protocol, TimeProvider.System, cancellationToken, MasqueApplicationProtocol.MaxDatagramFrameSize);
        await client.OpenAsync(cancellationToken, DatagramSettings);
        return new MasqueTestServer(log, events, time, origin);
    }

    /// <summary>Sends a CONNECT on stream 0 and waits for the server's answer.</summary>
    public static async Task<Http3TestResponse> ConnectAsync(Http3TestQuicClient client, CancellationToken cancellationToken, string path = UdpPath, params (string Name, string Value)[] extra)
    {
        client.Send(0, Connect(client, path, extra: extra));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0 || client.ResetCode(0) is not null, cancellationToken);
        return client.Response(0);
    }

    /// <summary>The path of a CONNECT-IP with no target or protocol scope (RFC 9484 section 3).</summary>
    public const string IpPath = "/.well-known/masque/ip/*/*/";

    /// <summary>Sends an extended CONNECT for <c>connect-ip</c> on stream 0 and waits for the server's answer.</summary>
    public static async Task<Http3TestResponse> ConnectIpAsync(Http3TestQuicClient client, CancellationToken cancellationToken, string path = IpPath, string protocol = "connect-ip")
    {
        client.Send(0, Connect(client, path, protocol));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0 || client.ResetCode(0) is not null, cancellationToken);
        return client.Response(0);
    }

    /// <summary>Sends a QUIC DATAGRAM frame carrying <paramref name="hex"/>.</summary>
    public static void SendDatagram(Http3TestQuicClient client, string hex) =>
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicDatagramFrame(Convert.FromHexString(hex))));

    /// <summary>Sends a DATAGRAM capsule (type 0x00) of <paramref name="valueHex"/> on stream 0, in one DATA frame.</summary>
    public static void SendDatagramCapsule(Http3TestQuicClient client, string valueHex) =>
        SendCapsule(client, "00", valueHex);

    /// <summary>Sends a capsule of <paramref name="typeHex"/> and <paramref name="valueHex"/> on stream 0, in one DATA frame.</summary>
    public static void SendCapsule(Http3TestQuicClient client, string typeHex, string valueHex) =>
        client.Send(0, Http3TestQuicClient.Frame(Http3FrameType.Data, Convert.FromHexString(typeHex + Convert.ToHexString(QuicVariableLengthInteger.Encode((ulong)valueHex.Length / 2)) + valueHex)));

    /// <summary>Sends a DATAGRAM capsule on stream 0 whose value is a context ID 0 and <paramref name="payloadLength"/> bytes, in one DATA frame cut into packets.</summary>
    public static void SendLargeDatagramCapsule(Http3TestQuicClient client, int payloadLength)
    {
        var value = "00" + new string('A', payloadLength * 2);
        var capsule = "00" + Convert.ToHexString(QuicVariableLengthInteger.Encode((ulong)payloadLength + 1)) + value;
        foreach (var piece in Http3TestQuicClient.Frame(Http3FrameType.Data, Convert.FromHexString(capsule)).Chunk(1000))
        {
            client.Send(0, piece);
        }
    }

    /// <summary>Reads what the server sends until <paramref name="condition"/> holds, acknowledging every new packet so the stream's credit and the congestion window open.</summary>
    public static Task AcknowledgeUntilAsync(Http3TestQuicClient client, Func<bool> condition, CancellationToken cancellationToken)
    {
        var acknowledged = 0;
        return client.UntilAsync(
            () =>
            {
                var received = client.Quic.PacketNumbersReceived[QuicPacketType.OneRtt].Count;
                if (received > acknowledged)
                {
                    acknowledged = received;
                    client.Flow.DeliverFromClient(client.Quic.SealOneRtt(client.Quic.AckFrame(QuicPacketType.OneRtt)));
                }

                return condition();
            },
            cancellationToken);
    }

    /// <summary>The payloads of the QUIC DATAGRAM frames the server sent, as hex.</summary>
    public static List<string> SentDatagramsHex(Http3TestQuicClient client) =>
        [.. client.OneRttFrames<QuicDatagramFrame>().Select(frame => Convert.ToHexString(frame.Data.Span))];

    /// <summary>Waits until <paramref name="condition"/> holds, as the client reads what the server sends.</summary>
    public static Task UntilAsync(Http3TestQuicClient client, Func<bool> condition, CancellationToken cancellationToken) =>
        client.UntilAsync(condition, cancellationToken);

    private static Func<byte[], byte[]> ReplaceParameters(string toHex)
    {
        const string before = "0504800080000604800080000704be8000000404be800000080480040000";
        var toHexFull = before + toHex;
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
