using System.Net;
using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Protocol.Http;

/// <summary>The SNI name and ECH outcome on the <see cref="TlsSession"/> an HTTP/3 connection is judged with (ADR-0240 decision 9).</summary>
[TestClass]
public sealed class Http3ApplicationProtocolEchTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(TlsEchOutcome.Accepted, "inner.test", "public.test")]
    [DataRow(TlsEchOutcome.Rejected, "public.test", null)]
    [DataRow(TlsEchOutcome.NotOffered, "localhost", null)]
    public async Task ServeAsync_Handshake_StartsTheConnectionWithTheSniNameAndEchOutcome(TlsEchOutcome outcome, string? serverName, string? outerName)
    {
        var token = TestContext.CancellationToken;
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null));
        using var client = Http3TestQuicClient.ForEchOutcome(outcome);
        var time = new ManualTimeProvider(HttpServerHarness.Now);
        var context = new ExchangeContext(
            1, new ListenUrl("https", "127.0.0.1", 18050), new IPEndPoint(0, 1), new IPEndPoint(0, 2), new RecordingExchangeLog(), time, token);
        var store = new ContentStore(HttpServerHarness.Root, HttpServerHarness.StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        _ = client.Serve(new Http3ApplicationProtocol(store, policy, [], context), time, token);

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
