using System.Security.Cryptography;
using Surl.Protocol.Abstractions;

namespace Surl.Quic;

/// <summary><see cref="QuicApplicationConnection.WaitForClientAbandonAsync"/> (RFC 9000 sections 3.1 and 3.5).</summary>
public sealed partial class QuicApplicationConnectionTests
{
    [TestMethod]
    public async Task WaitForClientAbandonAsync_CompletesOnAResetAStopSendingAndTheConnectionsEndOnly()
    {
        using var key = RSA.Create(2048);
        using var client = new UnitTestFlowClient();
        var token = TestContext.CancellationToken;
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resetSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var endSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cutOff = false;
        var protocol = new UnitTestApplicationProtocol(async (connection, serving) =>
        {
            var reset = (await connection.AcceptStreamAsync(serving))!;
            var stopped = (await connection.AcceptStreamAsync(serving))!;
            var open = (await connection.AcceptStreamAsync(serving))!;
            using (var early = new CancellationTokenSource())
            {
                var wait = connection.WaitForClientAbandonAsync(open, early.Token);
                await early.CancelAsync();
                try
                {
                    await wait;
                }
                catch (OperationCanceledException)
                {
                    cutOff = true;
                }
            }

            var resetting = connection.WaitForClientAbandonAsync(reset, serving);
            var stopping = connection.WaitForClientAbandonAsync(stopped, serving);
            var ending = connection.WaitForClientAbandonAsync(open, CancellationToken.None);
            waiting.SetResult();
            await resetting;
            resetSeen.SetResult();
            await stopping;
            stopSeen.SetResult();
            await ending;
            endSeen.SetResult();
        });

        var serving = client.Server(UnitTestCertificates.Options(key), protocol).ServeAsync(client.Flow, token);
        await client.CompleteHandshakeAsync(token);
        client.SendOneRtt(new QuicStreamFrame(0, 0, "a"u8.ToArray(), Fin: false));
        client.SendOneRtt(new QuicStreamFrame(4, 0, "b"u8.ToArray(), Fin: false));
        client.SendOneRtt(new QuicStreamFrame(8, 0, "c"u8.ToArray(), Fin: false));
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
        client.SendOneRtt(new QuicResetStreamFrame(0, 7, 1));
        await resetSeen.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
        client.SendOneRtt(new QuicStopSendingFrame(4, 7));
        await stopSeen.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
        client.SendOneRtt(new QuicConnectionCloseFrame(true, 0, 0, ReadOnlyMemory<byte>.Empty));
        await endSeen.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
        await client.FinishAsync(serving, token);

        Assert.IsTrue(cutOff);
    }
}
