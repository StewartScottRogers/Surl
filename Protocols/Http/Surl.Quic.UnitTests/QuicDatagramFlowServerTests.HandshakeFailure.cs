using System.Security.Cryptography;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Quic;

/// <summary>
/// A handshake that fails: <see cref="QuicDatagramFlowServer.ServeAsync"/> throws
/// <see cref="TlsHandshakeException"/> saying why, which the serving engine notes as it notes a
/// failed TLS handshake over TCP, and no byte on the wire is different for it (BL-3070).
/// </summary>
public sealed partial class QuicDatagramFlowServerTests
{
    [TestMethod]
    public async Task ServeAsync_NoCommonApplicationProtocol_ThrowsSayingSo()
    {
        using var key = RSA.Create(2048);
        using var client = new UnitTestFlowClient();

        var serving = client.Server(DoqOptions(key), IdleApplication()).ServeAsync(client.Flow, TestContext.CancellationToken);

        Assert.AreEqual(
            "surl closed the QUIC connection on the TLS alert NoApplicationProtocol (120), transport error 0x178: The client offers no ALPN protocol the server agrees (doq).",
            (await FailedHandshakeAsync(client, serving)).OperatorReason);
    }

    [TestMethod]
    public async Task ServeAsync_NoClientCertificateWhereOneIsRequired_ThrowsSayingSo()
    {
        using var key = RSA.Create(2048);
        using var client = new UnitTestFlowClient();
        var options = new QuicServerConnectionOptions
        {
            CertificateChain = [UnitTestCertificates.SelfSigned(key)],
            CertificateKey = key,
            TrustsClientCertificateChain = _ => true,
        };

        var serving = client.Server(options, IdleApplication()).ServeAsync(client.Flow, TestContext.CancellationToken);
        await client.CompleteHandshakeAsync(TestContext.CancellationToken);

        Assert.AreEqual(
            "surl closed the QUIC connection on the TLS alert CertificateRequired (116), transport error 0x174: The client sent no certificate, and one is required (RFC 8446 section 4.4.2.4).",
            (await FailedHandshakeAsync(client, serving)).OperatorReason);
    }

    [TestMethod]
    [DataRow(0x130UL, "", "the client closed the QUIC connection on the TLS alert UnknownCa (48), transport error 0x130", DisplayName = "unknown_ca")]
    [DataRow(0x1c8UL, "no\r\n\\\u00e9", "the client closed the QUIC connection on the TLS alert 200 (200), transport error 0x1c8, giving the reason \"no\\r\\n\\x5C\\xC3\\xA9\"", DisplayName = "an unnamed alert with a reason")]
    [DataRow(0x00UL, "", "the client closed the QUIC connection with NO_ERROR", DisplayName = "NO_ERROR")]
    [DataRow(0x0aUL, "", "the client closed the QUIC connection with transport error 0xa (ProtocolViolation)", DisplayName = "below the TLS alerts")]
    [DataRow(0x200UL, "", "the client closed the QUIC connection with transport error 0x200", DisplayName = "above the TLS alerts")]
    public async Task ServeAsync_ClientClosingDuringTheHandshake_ThrowsSayingWhatTheClientSaid(ulong errorCode, string reason, string note)
    {
        using var key = RSA.Create(2048);
        using var client = new UnitTestFlowClient();

        // Already cancelled, so the draining state ends as soon as the client's close begins it.
        var serving = client.Server(UnitTestCertificates.Options(key), IdleApplication())
            .ServeAsync(client.Flow, TestContext.CancellationToken, new CancellationToken(canceled: true));
        await client.UntilAsync(() => client.Client.ClientFinished is not null, TestContext.CancellationToken);
        client.Flow.DeliverFromClient(client.Client.SealHandshake(new QuicConnectionCloseFrame(false, errorCode, 0, Encoding.UTF8.GetBytes(reason))));

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));
        Assert.AreEqual(note, failure.OperatorReason);
    }

    [TestMethod]
    public async Task ServeAsync_ClientSilentPastTheIdleTimeoutBeforeTheHandshakeEnds_ThrowsSayingSo()
    {
        using var key = RSA.Create(2048);
        using var client = new UnitTestFlowClient();
        var options = new QuicServerConnectionOptions
        {
            CertificateChain = [UnitTestCertificates.SelfSigned(key)],
            CertificateKey = key,
            IdleTimeout = TimeSpan.FromSeconds(5),
            HandshakeTimeout = null,
        };

        var serving = client.Server(options, IdleApplication()).ServeAsync(client.Flow, TestContext.CancellationToken);
        await client.UntilAsync(
            () =>
            {
                client.Time.Advance(TimeSpan.FromSeconds(1));
                return serving.IsCompleted;
            },
            TestContext.CancellationToken);

        Assert.AreEqual(
            "no handshake within the QUIC idle timeout; the connection was discarded without a close",
            (await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => serving)).OperatorReason);
    }

    [TestMethod]
    public async Task ServeAsync_CancelledInTheClosingStateOfAFailedHandshake_StillThrowsSayingWhy()
    {
        using var key = RSA.Create(2048);
        using var client = new UnitTestFlowClient();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var serving = client.Server(DoqOptions(key), IdleApplication()).ServeAsync(client.Flow, cancellation.Token);
        await client.UntilAsync(() => client.HasClosed(), TestContext.CancellationToken);
        await cancellation.CancelAsync();

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken));
        StringAssert.Contains(failure.OperatorReason, "NoApplicationProtocol");
    }

    [TestMethod]
    public async Task ServeAsync_CloseOfAFailedHandshakeCannotBeSent_ThrowsTheFlowsFailure()
    {
        await Assert.ThrowsExactlyAsync<IOException>(() => ServeWithAnUnsendableHandshakeTimeoutCloseAsync(new IOException("the test fails the send")));
    }

    [TestMethod]
    public async Task ServeAsync_SendOfAFailedHandshakesCloseIsCancelled_StillThrowsSayingWhy()
    {
        var cancelled = new OperationCanceledException("the test cancels the send");

        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => ServeWithAnUnsendableHandshakeTimeoutCloseAsync(cancelled));

        Assert.AreEqual("no handshake within the head timeout of 5 s", failure.OperatorReason);
        Assert.AreSame(cancelled, failure.InnerException);
    }

    // Serves a client that never finishes its handshake, and fails the send of the close its timeout brings.
    private async Task ServeWithAnUnsendableHandshakeTimeoutCloseAsync(Exception sendFailure)
    {
        using var key = RSA.Create(2048);
        using var client = new UnitTestFlowClient();
        await using var flow = new UnitTestUnsendableDatagramFlow(client.Flow);
        var options = new QuicServerConnectionOptions
        {
            CertificateChain = [UnitTestCertificates.SelfSigned(key)],
            CertificateKey = key,
            HandshakeTimeout = TimeSpan.FromSeconds(5),
        };

        var serving = client.Server(options, IdleApplication()).ServeAsync(flow, TestContext.CancellationToken);
        await client.UntilAsync(
            () => client.Client.ClientFinished is not null && flow.IsWaitingForTheClient && client.Time.PendingTimerCount > 0,
            TestContext.CancellationToken);
        flow.SendFailure = sendFailure;
        client.Time.Advance(TimeSpan.FromSeconds(5));

        await serving.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
    }

    private static UnitTestApplicationProtocol IdleApplication() => new((_, _) => Task.CompletedTask);

    private async Task<TlsHandshakeException> FailedHandshakeAsync(UnitTestFlowClient client, Task serving)
    {
        var failure = await Assert.ThrowsExactlyAsync<TlsHandshakeException>(() => client.FinishAsync(serving, TestContext.CancellationToken));
        Assert.AreEqual("The TLS handshake failed.", failure.Message);
        return failure;
    }
}
