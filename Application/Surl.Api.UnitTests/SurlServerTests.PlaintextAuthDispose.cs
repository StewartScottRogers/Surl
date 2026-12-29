using System.Text;

namespace Surl.Api;

// BL-2808: a server with --allow-plaintext-auth on a ManualTimeProvider stops without the clock moving.
public sealed partial class SurlServerTests
{
    // The 401 tells a stop that ended the refusal delay (BL-2818) from one that waited out the serving engine's
    // shutdown grace period: at the period's end the exchange is cancelled and nothing is written. No elapsed time
    // is measured (BL-3071), and the timeout only ends a hang.
    [TestMethod]
    [Timeout(60000)]
    public async Task DisposeAsync_PlaintextAuthServerOnAManualClockWithARefusedLoginWaiting_AnswersTheRefusalWithoutTheClockMoving()
    {
        var seams = new ApiTestSeams();
        var options = BearerOptions(true);
        var clock = new ManualTimeProvider();
        options.TimeProvider = clock;
        var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(HttpGetWithBearer("wrong-token")));
        seams.ListenerFactory.Accept("http", connection);
        await clock.WaitForTimerAsync(TimeSpan.FromSeconds(1), TestContext.CancellationToken);

        await server.DisposeAsync();

        Assert.IsTrue(connection.Disposed.IsCompleted);
        StringAssert.StartsWith(Encoding.ASCII.GetString(connection.WrittenToClient), "HTTP/1.1 401 ");
    }
}
