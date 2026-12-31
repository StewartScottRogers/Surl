using System.Security.Cryptography;
using Surl.Protocol.Abstractions;
using Surl.Tls13;

namespace Surl.Quic;

/// <summary>Encrypted Client Hello on QUIC (ADR-0240 decisions 5 and 8): <see cref="QuicServerConnectionOptions.EchKeys"/> reaches the handshake.</summary>
public sealed partial class QuicServerConnectionTests
{
    private const byte EchConfigId = 7;

    [TestMethod]
    public void ReceiveDatagram_EchOfferToAServedKey_CompletesOnTheInnerClientHello()
    {
        using var key = RSA.Create(2048);
        var echKey = UnitTestEchClientHello.ServerKey(EchConfigId);

        using var client = HandshakeWithEchOffer(key, [echKey], echKey.Config, offerIsAccepted: true, out var server);

        using (server)
        {
            // The client's transcript is over the ClientHelloInner, so the server's Finished verified only if it ran on it.
            Assert.IsTrue(server.IsHandshakeComplete);
            Assert.IsNull(client.Tls.RetryConfigs());
            Assert.AreEqual(TlsEchOutcome.Accepted, server.EchOutcome);
            Assert.AreEqual("inner.test", server.ServerName);
            Assert.AreEqual("public.test", server.EchOuterServerName);
        }
    }

    [TestMethod]
    public void EchOutcome_BeforeAnyDatagramAndWithoutAnOffer_IsNotOffered()
    {
        using var key = RSA.Create(2048);
        using var server = new QuicServerConnection(UnitTestCertificates.Options(key), new UnitTestTimeProvider(), RandomNumberGenerator.Create());

        Assert.AreEqual(TlsEchOutcome.NotOffered, server.EchOutcome);
        Assert.IsNull(server.EchOuterServerName);
        Assert.IsNull(server.ServerName);

        using var client = UnitTestQuicClient.FromRecording(UnitTestExchange.DefaultFixture);
        server.ReceiveDatagram(client.InitialDatagrams[0]);

        Assert.AreEqual(TlsEchOutcome.NotOffered, server.EchOutcome);
        // One datagram of the recorded Initials does not hold the whole ClientHello, so no name is read yet.
        Assert.IsNull(server.ServerName);
    }

    [TestMethod]
    [DataRow(EchConfigId, DisplayName = "a payload no key opens, as GREASE sends")]
    [DataRow((byte)8, DisplayName = "an unknown config_id")]
    public void ReceiveDatagram_EchOfferNoServedKeyOpens_CompletesOnTheOuterClientHelloWithRetryConfigs(byte offeredConfigId)
    {
        using var key = RSA.Create(2048);
        var served = UnitTestEchClientHello.ServerKey(EchConfigId);
        var offered = UnitTestEchClientHello.ServerKey(offeredConfigId);

        using var client = HandshakeWithEchOffer(key, [served], offered.Config, offerIsAccepted: false, out var server);

        using (server)
        {
            Assert.IsTrue(server.IsHandshakeComplete);
            CollectionAssert.AreEqual(EchConfigList.Write([served.Config]), client.Tls.RetryConfigs());
            Assert.AreEqual(TlsEchOutcome.Rejected, server.EchOutcome);
            Assert.IsNull(server.EchOuterServerName);
            Assert.AreEqual("public.test", server.ServerName);
        }
    }

    [TestMethod]
    public void ReceiveDatagram_EchOfferToAServerWithoutKeys_CompletesOnTheOuterClientHelloWithoutRetryConfigs()
    {
        using var key = RSA.Create(2048);
        var offered = UnitTestEchClientHello.ServerKey(EchConfigId);

        using var client = HandshakeWithEchOffer(key, [], offered.Config, offerIsAccepted: false, out var server);

        using (server)
        {
            Assert.IsTrue(server.IsHandshakeComplete);
            Assert.IsNull(client.Tls.RetryConfigs());
            Assert.AreEqual(TlsEchOutcome.Rejected, server.EchOutcome);
        }
    }

    private static UnitTestQuicClient HandshakeWithEchOffer(
        RSA key, IReadOnlyList<EchServerKey> served, EchConfig sealedTo, bool offerIsAccepted, out QuicServerConnection server)
    {
        var options = new QuicServerConnectionOptions
        {
            CertificateChain = [UnitTestCertificates.SelfSigned(key)],
            CertificateKey = key,
            EchKeys = served,
        };
        server = new QuicServerConnection(options, new UnitTestTimeProvider(), RandomNumberGenerator.Create());
        var client = UnitTestQuicClient.WithoutRecording();
        var hello = new UnitTestEchClientHello(client.Tls.PublicKey, client.SourceConnectionId, sealedTo);
        client.OfferClientHello(hello.Outer, offerIsAccepted ? hello.Inner : hello.Outer);

        client.Receive(server.ReceiveDatagram(client.InitialDatagrams[0]).Datagrams);
        client.Receive(server.ReceiveDatagram(client.FinishedDatagram()).Datagrams);
        return client;
    }
}
