using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2529: a stop tells a test why it was not clean, and releases everything however it ended.
public sealed partial class SurlServerTests
{
    private const string StopFailureDataDirectory = "served";

    private SurlServerOptions OptionsWithABrokenCalendar(
        Exception saveFailure, Action<ISurlEventPublisher>? takeEvents = null)
    {
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.DataDirectory = StopFailureDataDirectory;
        options.Stores.Add(new SurlStoreRegistration(Calendar, services =>
        {
            takeEvents?.Invoke(services.Events);
            return new CalendarStore { SaveFailure = saveFailure };
        }));
        return options;
    }

    [TestMethod]
    public async Task StopAsync_ServingCrashed_ReturnsInternalErrorAndStopFailureSaysWhy()
    {
        var seams = new ApiTestSeams(new FakeListenerFactory { AcceptFailure = new InvalidOperationException("accept broke") });
        var server = await SurlServer.StartAsync(ApiTestSeams.Options("http://127.0.0.1:0"), seams.Host, TestContext.CancellationToken);

        var exitCode = await server.StopAsync(TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.InternalError, exitCode);
        Assert.AreEqual("(125) Internal error: accept broke", server.StopFailure);
    }

    [TestMethod]
    public async Task StopAsync_ACleanStop_LeavesStopFailureNull()
    {
        var seams = new ApiTestSeams();
        var server = await SurlServer.StartAsync(ApiTestSeams.Options("http://127.0.0.1:0"), seams.Host, TestContext.CancellationToken);

        Assert.IsNull(server.StopFailure);
        var exitCode = await server.StopAsync(TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(server.StopFailure);
    }

    [TestMethod]
    public async Task StopAsync_AStoreCannotBeSavedUnderTheDataDirectory_ReturnsCouldNotWriteFileAndStopFailureSaysWhy()
    {
        var seams = new ApiTestSeams();
        var server = await SurlServer.StartAsync(
            OptionsWithABrokenCalendar(new IOException("disk full")), seams.Host, TestContext.CancellationToken);

        var exitCode = await server.StopAsync(TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotWriteFile, exitCode);
        StringAssert.StartsWith(server.StopFailure, "(23) Could not write ");
        StringAssert.EndsWith(server.StopFailure, ": disk full");
        Assert.IsFalse(seams.IsHeld(Path.GetFullPath(StopFailureDataDirectory)) || seams.IsHeld(StopFailureDataDirectory));
    }

    [TestMethod]
    public async Task StopAsync_TheRecordingPumpFaulted_StillReleasesTheListenersAndTheDataDirectoryThenThrows()
    {
        var seams = new ApiTestSeams();
        ISurlEventPublisher? events = null;
        var options = OptionsWithABrokenCalendar(new IOException("unused"), published => events = published);
        options.RecordExchanges = true;
        var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        // A listen URL no System.Uri reads faults the recording's pump.
        events!.Publish(new ExchangeStartedEvent(1, "not a listen url", "http", new IPEndPoint(IPAddress.Loopback, 1)));
        await Assert.ThrowsExactlyAsync<UriFormatException>(() => server.StopAsync(TestContext.CancellationToken));

        Assert.AreEqual(0, seams.ListenerFactory.OpenListenerCount);
        Assert.IsFalse(seams.IsHeld(Path.GetFullPath(StopFailureDataDirectory)) || seams.IsHeld(StopFailureDataDirectory));
    }
}
