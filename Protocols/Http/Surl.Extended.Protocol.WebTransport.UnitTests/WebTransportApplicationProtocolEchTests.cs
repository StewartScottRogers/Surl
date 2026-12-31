using System.Net;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>The SNI name and ECH outcome on the <see cref="TlsSession"/> a WebTransport connection is judged with (ADR-0240 decision 9).</summary>
[TestClass]
public sealed class WebTransportApplicationProtocolEchTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(TlsEchOutcome.Accepted, "inner.test", "public.test")]
    [DataRow(TlsEchOutcome.Rejected, "public.test", null)]
    [DataRow(TlsEchOutcome.NotOffered, "localhost", null)]
    public async Task ServeAsync_Handshake_StartsTheConnectionWithTheSniNameAndEchOutcome(TlsEchOutcome outcome, string? serverName, string? outerName)
    {
        var token = TestContext.CancellationToken;
        var policy = new UnitTestAuthenticationPolicy(allowAnonymous: true);
        using var client = Http3TestQuicClient.ForEchOutcome(outcome);
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
        var context = new ExchangeContext(
            1, new ListenUrl("webtransport", "127.0.0.1", 18050), new IPEndPoint(0, 1), new IPEndPoint(0, 2), new RecordingExchangeLog(), time, token);
        _ = client.Serve(new WebTransportApplicationProtocol("/echo", policy, context), time, token);

        await client.CompleteHandshakeAsync(token);
        await client.UntilAsync(() => policy.StartedTlsSessions.Count > 0, token);
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicConnectionCloseFrame(true, 0x100, 0, ReadOnlyMemory<byte>.Empty)));
        await client.FinishAsync(token);

        var session = policy.StartedTlsSessions.Single()!;
        Assert.AreEqual(serverName, session.ServerName);
        Assert.AreEqual(outcome, session.EchOutcome);
        Assert.AreEqual(outerName, session.EchOuterServerName);
    }
}
