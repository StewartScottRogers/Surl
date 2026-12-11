using System.Text;

namespace Surl.Api;

// BL-2808: a server with --allow-plaintext-auth on a ManualTimeProvider stops without the clock moving.
public sealed partial class SurlServerTests
{
    [TestMethod]
    [Timeout(4000)]
    public async Task DisposeAsync_PlaintextAuthServerOnAManualClockWithARefusedLoginWaiting_FinishesAtOnceWithoutTheClockMoving()
    {
        var seams = new ApiTestSeams();
        var options = BearerOptions(true);
        var clock = new ManualTimeProvider();
        options.TimeProvider = clock;
        var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(HttpGetWithBearer("wrong-token")));
        seams.ListenerFactory.Accept("http", connection);
        await clock.WaitForTimerAsync(TimeSpan.FromSeconds(1), TestContext.CancellationToken);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        await server.DisposeAsync();

        Assert.IsTrue(connection.Disposed.IsCompleted);
        Assert.IsLessThan(TimeSpan.FromSeconds(2), stopwatch.Elapsed);
    }
}
