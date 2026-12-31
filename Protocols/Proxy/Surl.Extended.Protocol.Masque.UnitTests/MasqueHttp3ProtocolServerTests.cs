using System.Buffers;
using System.Net;
using Surl.Cryptography.Hpke;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using Surl.Tls13;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The server <c>surl</c> registers for <c>masque</c> (BL-2850): its scheme, the certificate it waits for, and the QUIC connections it serves through an in-memory datagram flow.</summary>
[TestClass]
public sealed class MasqueHttp3ProtocolServerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task ServeAsync_ClientSilentPastTheHeadTimeoutBeforeTheHandshakeEnds_ThrowsSayingSo()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var time = new ManualTimeProvider(Now);
        var context = NewContext(time, Token);
        var serving = StartServing(client, context, TimeSpan.Zero);
        await client.UntilAsync(
            () =>
            {
                time.Advance(TimeSpan.FromSeconds(10));
                return serving.IsCompleted;
            },
            Token);

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => serving);
        Assert.AreEqual($"no handshake within the head timeout of {context.Limits.HeadTimeout.TotalSeconds} s", failure.OperatorReason);
    }

    [TestMethod]
    public void Schemes_IsMasqueOnly()
    {
        CollectionAssert.AreEqual(new[] { "masque" }, NewServer(() => null).Schemes.ToArray());
    }

    [TestMethod]
    public async Task ConstructorAndMethods_NullArguments_Throw()
    {
        var policy = new AnonymousAuthenticationPolicy();
        var connector = new InMemoryUdpOriginConnector();
        var server = NewServer(() => null);
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);

        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueHttp3ProtocolServer(null!, () => null, connector, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueHttp3ProtocolServer(policy, null!, connector, TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MasqueHttp3ProtocolServer(policy, () => null, null!, TimeSpan.Zero));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(null!, NewContext(new ManualTimeProvider(Now), Token)));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(client.Flow, null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.WriteRefusalAsync(null!, ConnectionRefusal.TooManyConnections, Token).AsTask());
    }

    [TestMethod]
    public async Task ServeAsync_NoCertificateYet_ReturnsAtOnceAndSendsNothing()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);

        await NewServer(() => null).ServeAsync(client.Flow, NewContext(new ManualTimeProvider(Now), Token)).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.IsEmpty(client.Flow.SentDatagrams);
    }

    [TestMethod]
    public async Task ServeAsync_CertificateServed_AgreesH3AndRelaysAUdpDatagramBothWays()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var origin = new InMemoryUdpOriginConnector();
        var serving = StartServing(client, NewContext(new ManualTimeProvider(Now), Token), TimeSpan.FromSeconds(30), origin);
        await client.OpenAsync(Token, UnitTestMasque.DatagramSettings);

        var response = await UnitTestMasque.ConnectAsync(client, Token, "/.well-known/masque/udp/192.0.2.1/53/");
        var flow = origin.Flows.Single();
        UnitTestMasque.SendDatagram(client, "00" + "00" + "AABBCC");
        await client.UntilAsync(() => flow.SentDatagrams.Count == 1, Token);
        flow.DeliverFromOrigin(Convert.FromHexString("010203"));
        await client.UntilAsync(() => UnitTestMasque.SentDatagramsHex(client).Count == 1, Token);

        Assert.AreEqual("h3", client.Quic.Tls.ApplicationProtocol);
        Assert.AreEqual("200", response.Status);
        CollectionAssert.Contains(response.RegularFields, "capsule-protocol: ?1");
        Assert.AreEqual("192.0.2.1", origin.Requests.Single().Host);
        Assert.AreEqual(53, origin.Requests.Single().Port);
        CollectionAssert.AreEqual(Convert.FromHexString("AABBCC"), flow.SentDatagrams[0]);
        Assert.AreEqual("00" + "00" + "010203", UnitTestMasque.SentDatagramsHex(client)[0]);
        Assert.IsFalse(serving.IsCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_TunnelOpened_PublishesItsEventsOnTheExchangesStream()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var events = new RecordingSurlEventPublisher();
        _ = StartServing(client, NewContext(new ManualTimeProvider(Now), Token) with { Events = events }, TimeSpan.FromSeconds(30));
        await client.OpenAsync(Token, UnitTestMasque.DatagramSettings);

        await UnitTestMasque.ConnectAsync(client, Token);
        await client.UntilAsync(() => events.Events.OfType<MasqueTunnelEvent>().Any(), Token);

        Assert.IsTrue(events.Events.OfType<MasqueTunnelEvent>().Any());
    }

    [TestMethod]
    public async Task ServeAsync_ListenPathPrefix_ServesTheTemplateUnderItAndRefusesTheBarePath()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var listenUrl = new ListenUrl("masque", "127.0.0.1", 18050) { Path = "/p/" }.WithBoundPort(18050);
        _ = StartServing(client, NewContext(new ManualTimeProvider(Now), Token, listenUrl), TimeSpan.FromSeconds(30));
        await client.OpenAsync(Token, UnitTestMasque.DatagramSettings);

        var under = await UnitTestMasque.ConnectAsync(client, Token, "/p" + UnitTestMasque.UdpPath);
        client.Send(4, UnitTestMasque.Connect(client, UnitTestMasque.UdpPath));
        await client.UntilAsync(() => client.StreamSent(4).Data.Length > 0 || client.ResetCode(4) is not null, Token);

        Assert.AreEqual("200", under.Status);
        Assert.AreEqual("404", client.Response(4).Status);
    }

    [TestMethod]
    public async Task ServeAsync_CertificateServed_SendsMaxDatagramFrameSize65535()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var serving = StartServing(client, NewContext(new ManualTimeProvider(Now), Token), TimeSpan.FromSeconds(30));
        await client.OpenAsync(Token, UnitTestMasque.DatagramSettings);

        var parameters = QuicTransportParameters.Read(client.Quic.Tls.ServerTransportParameters());

        Assert.AreEqual(65535UL, parameters.MaxDatagramFrameSize);
        Assert.IsFalse(serving.IsCompleted);
    }

    [TestMethod]
    public async Task ServeAsync_IdleFlow_IsClosedAfterTheIdleTimeoutOnTheClock()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var time = new ManualTimeProvider(Now);
        var serving = StartServing(client, NewContext(time, Token), TimeSpan.FromSeconds(5));
        await client.OpenAsync(Token, UnitTestMasque.DatagramSettings);
        await UnitTestMasque.ConnectAsync(client, Token);
        Assert.IsFalse(serving.IsCompleted);

        await client.UntilAsync(
            () =>
            {
                time.Advance(TimeSpan.FromSeconds(10));
                return serving.IsCompleted;
            },
            Token);

        await serving.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    [TestMethod]
    [DataRow(-1, DisplayName = "No head timeout")]
    [DataRow(0, DisplayName = "A head timeout longer than a timer can wait")]
    [DataRow(30, DisplayName = "A head timeout")]
    public async Task ServeAsync_AnyHeadTimeout_StillCompletesTheHandshake(int seconds)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var headTimeout = seconds switch
        {
            -1 => Timeout.InfiniteTimeSpan,
            0 => TimeSpan.FromDays(60),
            _ => TimeSpan.FromSeconds(seconds),
        };
        var context = NewContext(new ManualTimeProvider(Now), Token) with { Limits = ExchangeLimits.Default with { HeadTimeout = headTimeout } };
        _ = StartServing(client, context, TimeSpan.Zero);
        await client.OpenAsync(Token, UnitTestMasque.DatagramSettings);

        var response = await UnitTestMasque.ConnectAsync(client, Token);

        Assert.AreEqual("200", response.Status);
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledBeforeTheHandshakeCompletes_StopsTheConnection()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        using var exchange = new CancellationTokenSource();
        var serving = StartServing(client, NewContext(new ManualTimeProvider(Now), exchange.Token), TimeSpan.Zero);

        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), Token));
    }

    [TestMethod]
    public async Task ServeAsync_ExchangeCancelledWhileServing_LeavesTheEndingToTheHttp3Server()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        using var exchange = new CancellationTokenSource();
        var time = new ManualTimeProvider(Now);
        var serving = StartServing(client, NewContext(time, exchange.Token), TimeSpan.Zero);
        await client.OpenAsync(Token, UnitTestMasque.DatagramSettings);
        await UnitTestMasque.ConnectAsync(client, Token);

        await exchange.CancelAsync();
        await client.UntilAsync(
            () =>
            {
                time.Advance(TimeSpan.FromSeconds(1));
                return client.CloseCode is not null;
            },
            Token);
        time.Advance(TimeSpan.FromMinutes(1));
        await serving.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.AreEqual(0x100UL, client.CloseCode);
    }

    [TestMethod]
    public void Server_HasAGracefulCloseOfItsOwnForACutFlow()
    {
        var server = Assert.IsInstanceOfType<IGracefulCutDatagramProtocolServer>(NewServer(() => null));

        Assert.IsTrue(server.ClosesCutFlowsGracefully(new ListenUrl("masque", "127.0.0.1", 18050)));
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task WriteRefusalAsync_AVersion1Initial_SendsOneInitialPacket(ConnectionRefusal refusal)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);

        await NewServer(() => null).WriteRefusalAsync(client.Flow, refusal, Token);

        Assert.HasCount(1, client.Flow.SentDatagrams);
    }

    [TestMethod]
    public async Task WriteRefusalAsync_FirstDatagramNotAVersion1Initial_SendsNoBytes()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var first = client.Quic.InitialDatagrams[0].ToArray();
        first[4] = 0x02;
        await using var flow = new InMemoryDatagramFlow(first);

        await NewServer(() => null).WriteRefusalAsync(flow, ConnectionRefusal.TooManyConnections, Token);

        Assert.IsEmpty(flow.SentDatagrams);
    }

    [TestMethod]
    public void CreateRedactor_ProxyAuthorizationHeadersFrame_IsLoggedWithItsValueAsStars()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        var frame = client.Headers((":method", "CONNECT"), ("proxy-authorization", "Basic c2VrcmV0"));
        var redactor = NewServer(() => null).CreateRedactor(new ExchangeRedactionContext(1, "masque"));
        var output = new ArrayBufferWriter<byte>();

        redactor.Redact(frame, output);
        redactor.Flush(output);

        byte[] expected = [.. frame[..2], .. "****"u8];
        CollectionAssert.AreEqual(expected, output.WrittenSpan.ToArray());
    }

    [TestMethod]
    public void CreateRedactor_DecodedProxyAuthorizationLine_IsLoggedAsStars()
    {
        var redactor = NewServer(() => null).CreateRedactor(new ExchangeRedactionContext(1, "masque"));
        var output = new ArrayBufferWriter<byte>();

        Assert.IsInstanceOfType<IDecodedTextReceivedBytesRedactor>(redactor)
            .RedactDecodedText(System.Text.Encoding.ASCII.GetBytes(":method: CONNECT\r\nproxy-authorization: Basic c2VrcmV0\r\n"), output);

        var logged = System.Text.Encoding.ASCII.GetString(output.WrittenSpan);
        Assert.DoesNotContain("c2VrcmV0", logged);
        Assert.Contains("proxy-authorization: ****", logged);
    }

    [TestMethod]
    public async Task ServeAsync_EchKeysOfTheCertificate_ReachTheHandshake()
    {
        using var client = new Http3TestQuicClient(OfferUnknownEchType);
        var certificate = new MasqueServerCertificate([client.SelfSignedCertificate()], client.Key) { EchKeys = [EchKey()] };
        var time = new ManualTimeProvider(Now);

        await AssertTheEchOfferIsReadAsync(client, time, NewServer(() => certificate).ServeAsync(client.Flow, NewContext(time, Token)));
    }

    // The recorded psk_key_exchange_modes made into an encrypted_client_hello of a type RFC 9849 does not define, as long:
    // a server given ECH keys reads it and aborts, and one without them ignores it.
    private static byte[] OfferUnknownEchType(byte[] hello)
    {
        var copy = hello.ToArray();
        var at = copy.AsSpan().IndexOf(Convert.FromHexString("002d00020101"));
        Assert.IsGreaterThanOrEqualTo(0, at, "The recorded ClientHello holds no psk_key_exchange_modes.");
        Convert.FromHexString("fe0d00020201").CopyTo(copy, at);
        return copy;
    }

    private static EchServerKey EchKey()
    {
        var privateKey = new byte[HpkeBaseMode.KeySize];
        privateKey[0] = 8;
        var contents = new EchConfigContents(7, 0x0020, HpkeBaseMode.ComputePublicKey(privateKey), [new EchCipherSuite(1, 1)], 64, "public.test", []);
        return new EchServerKey(EchConfig.Create(contents), privateKey);
    }

    private async Task AssertTheEchOfferIsReadAsync(Http3TestQuicClient client, ManualTimeProvider time, Task serving)
    {
        await client.UntilAsync(
            () =>
            {
                time.Advance(TimeSpan.FromSeconds(1));
                return serving.IsCompleted;
            },
            Token);

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => serving);
        StringAssert.Contains(failure.OperatorReason, "ECHClientHello type 2");
    }
    private static MasqueHttp3ProtocolServer NewServer(Func<MasqueServerCertificate?> certificate, IUdpOriginConnector? connector = null, TimeSpan idleTimeout = default) =>
        new(new AnonymousAuthenticationPolicy(), certificate, connector ?? new InMemoryUdpOriginConnector(), idleTimeout);

    private static ExchangeContext NewContext(TimeProvider time, CancellationToken token, ListenUrl? listenUrl = null) => new(
        1,
        listenUrl ?? new ListenUrl("masque", "127.0.0.1", 18050).WithBoundPort(18050),
        new IPEndPoint(IPAddress.Loopback, 18050),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        time,
        token);

    private static Task StartServing(Http3TestQuicClient client, ExchangeContext context, TimeSpan idleTimeout, IUdpOriginConnector? connector = null)
    {
        var certificate = new MasqueServerCertificate([client.SelfSignedCertificate()], client.Key);
        return NewServer(() => certificate, connector, idleTimeout).ServeAsync(client.Flow, context);
    }
}
