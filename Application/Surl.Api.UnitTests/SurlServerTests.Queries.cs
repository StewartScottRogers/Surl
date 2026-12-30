using Surl.Protocol.Abstractions;

namespace Surl.Api;

public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task FindExchangesAndWaitForExchangeAsync_AServerOnHttpAndFtp_FindTheFtpExchangeByScheme()
    {
        var (seams, connections) = HttpAndFtpSeams();
        var options = HttpAndFtpOptions();

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await WaitUntilDisposedAsync(connections);
        var ftp = new SurlEventQuery { Scheme = "ftp" };
        var found = server.FindExchanges(ftp);
        var waited = await server.WaitForExchangeAsync(ftp, TimeSpan.FromSeconds(30), TestContext.CancellationToken);

        Assert.AreEqual(server.BoundUrls[1], found.Single().ListenUrl);
        Assert.AreEqual(found.Single().ExchangeId, waited.ExchangeId);
    }

    [TestMethod]
    public async Task FindEventsAndWaitForEventAsync_AServerOnHttpAndFtp_FindTheEndOfTheHttpExchange()
    {
        var (seams, connections) = HttpAndFtpSeams();
        var options = HttpAndFtpOptions();

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await WaitUntilDisposedAsync(connections);
        var httpEnded = new SurlEventQuery { Scheme = "http", Kind = SurlEventKind.ExchangeEnded };
        var waited = await server.WaitForEventAsync(httpEnded, TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var found = server.FindEvents(httpEnded);

        Assert.IsInstanceOfType<ExchangeEndedEvent>(waited);
        Assert.AreEqual(waited, found.Single());
        Assert.AreEqual(0, server.DroppedEventCount);
    }

    [TestMethod]
    public async Task WaitForEventAsyncAndWaitForExchangeAsync_PendingWhenTheServerStops_FailSayingTheServerStopped()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.RecordExchanges = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var waitingForEvent = server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.ExchangeEnded }, Timeout.InfiniteTimeSpan, TestContext.CancellationToken);
        var waitingForExchange = server.WaitForExchangeAsync(new SurlEventQuery(), Timeout.InfiniteTimeSpan, TestContext.CancellationToken);

        await server.StopAsync(TestContext.CancellationToken);

        foreach (Task waiting in new Task[] { waitingForEvent, waitingForExchange })
        {
            var exception = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(30)));
            StringAssert.Contains(exception.Message, "The server stopped");
        }
    }

    [TestMethod]
    public async Task WaitForEventAsync_AfterStopAsync_ReturnsARecordedMatchAndOtherwiseFails()
    {
        var (seams, connections) = HttpAndFtpSeams();
        await using var server = await SurlServer.StartAsync(HttpAndFtpOptions(), seams.Host, TestContext.CancellationToken);
        await WaitUntilDisposedAsync(connections);
        await server.StopAsync(TestContext.CancellationToken);

        var recordedEvent = await server.WaitForEventAsync(
            new SurlEventQuery { Scheme = "http", Kind = SurlEventKind.ExchangeEnded }, Timeout.InfiniteTimeSpan, TestContext.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var recordedExchange = await server.WaitForExchangeAsync(
            new SurlEventQuery { Scheme = "ftp" }, Timeout.InfiniteTimeSpan, TestContext.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var none = new SurlEventQuery { Scheme = "smtp" };
        var noEvent = server.WaitForEventAsync(none, Timeout.InfiniteTimeSpan, TestContext.CancellationToken);
        var noExchange = server.WaitForExchangeAsync(none, Timeout.InfiniteTimeSpan, TestContext.CancellationToken);

        Assert.IsInstanceOfType<ExchangeEndedEvent>(recordedEvent);
        Assert.AreEqual("ftp", recordedExchange.Scheme);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => noEvent.WaitAsync(TimeSpan.FromSeconds(30)));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => noExchange.WaitAsync(TimeSpan.FromSeconds(30)));
    }
    [TestMethod]
    public async Task Queries_RecordingOff_ThrowAsExchangesDoes()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        var query = new SurlEventQuery();

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => server.FindExchanges(query)).Message, "RecordExchanges is off");
        Assert.ThrowsExactly<InvalidOperationException>(() => server.FindEvents(query));
        Assert.ThrowsExactly<InvalidOperationException>(() => server.DroppedEventCount);
        Assert.ThrowsExactly<InvalidOperationException>(() => server.WaitForExchangeAsync(query, TimeSpan.FromSeconds(1), TestContext.CancellationToken));
        Assert.ThrowsExactly<InvalidOperationException>(() => server.WaitForEventAsync(query, TimeSpan.FromSeconds(1), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task WaitForEventAsync_RecordingOff_ThrowsNamingTheMemberAskedFor()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options("http://127.0.0.1:0"), seams.Host, TestContext.CancellationToken);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(
            () => server.WaitForEventAsync(new SurlEventQuery(), TimeSpan.FromSeconds(1), TestContext.CancellationToken));

        StringAssert.StartsWith(exception.Message, "RecordExchanges is off");
        StringAssert.Contains(exception.Message, "WaitForEventAsync");
        Assert.DoesNotContain("read Exchanges", exception.Message);
    }

    [TestMethod]
    [DataRow("Exchanges")]
    [DataRow("DroppedExchangeCount")]
    [DataRow("DroppedEventCount")]
    [DataRow("FindExchanges")]
    [DataRow("FindEvents")]
    [DataRow("WaitForExchangeAsync")]
    public async Task Members_RecordingOff_EachMessageNamesItsMember(string member)
    {
        var seams = new ApiTestSeams();
        var query = new SurlEventQuery();
        var timeout = TimeSpan.FromSeconds(1);
        await using var server = await SurlServer.StartAsync(ApiTestSeams.Options("http://127.0.0.1:0"), seams.Host, TestContext.CancellationToken);

        Action call = member switch
        {
            "Exchanges" => () => _ = server.Exchanges,
            "DroppedExchangeCount" => () => _ = server.DroppedExchangeCount,
            "DroppedEventCount" => () => _ = server.DroppedEventCount,
            "FindExchanges" => () => server.FindExchanges(query),
            "FindEvents" => () => server.FindEvents(query),
            _ => () => _ = server.WaitForExchangeAsync(query, timeout, TestContext.CancellationToken),
        };
        var exception = Assert.ThrowsExactly<InvalidOperationException>(call);

        StringAssert.StartsWith(exception.Message, "RecordExchanges is off");
        StringAssert.EndsWith(exception.Message, $"to use {member}.");
    }

    [TestMethod]
    public async Task Queries_ANullQuery_ThrowArgumentNullException()
    {
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.RecordExchanges = true;

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        Assert.ThrowsExactly<ArgumentNullException>(() => server.FindExchanges(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => server.FindEvents(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => server.WaitForExchangeAsync(null!, TimeSpan.FromSeconds(1), TestContext.CancellationToken));
        Assert.ThrowsExactly<ArgumentNullException>(() => server.WaitForEventAsync(null!, TimeSpan.FromSeconds(1), TestContext.CancellationToken));
    }
}
