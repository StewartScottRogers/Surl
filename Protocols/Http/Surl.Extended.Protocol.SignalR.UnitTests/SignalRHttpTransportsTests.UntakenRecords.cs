namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The bound on the records a Long Polling connection holds while no poll takes them (ADR-0119,
/// decision 7 and amendment 3): <see cref="SignalRHubSession.MaxUnsentBytes"/>, past which the connection ends.
/// </summary>
public sealed partial class SignalRHttpTransportsTests
{
    private const string UntakenRecordsEndNote =
        "SignalR connection ended: a record would have left more than 1048576 bytes untaken by any poll.";

    // Its Completion is a record of 100042 bytes: ten fit under the bound and an eleventh would pass it.
    private static readonly string LongArgument = new('a', 100000);

    private static readonly string LongEcho =
        "{\"type\":1,\"invocationId\":\"1\",\"target\":\"Echo\",\"arguments\":[\"" + LongArgument + "\"]}\u001e";

    private static readonly string LongEchoAnswer = "{\"type\":3,\"invocationId\":\"1\",\"result\":\"" + LongArgument + "\"}\u001e";

    [TestMethod]
    public async Task AnswerAsync_LongPollingPostsNeverPolled_EndsOnceTheUntakenRecordsWouldPassTheBound()
    {
        var harness = new SignalRServerHarness();
        var id = await OpenLongPollingAsync(harness);
        for (var posted = 1; posted <= 10; posted++)
        {
            Assert.StartsWith("HTTP/1.1 200 OK\r\n", await harness.SendRawAsync(Post(id, LongEcho)).WaitAsync(WaitLimit));
        }

        Assert.AreEqual(1, harness.Connections.Count);
        Assert.DoesNotContain(UntakenRecordsEndNote, harness.Log.Notes);

        await harness.SendRawAsync(Post(id, LongEcho)).WaitAsync(WaitLimit);

        await WaitForCountAsync(harness, 0);
        Assert.Contains(UntakenRecordsEndNote, harness.Log.Notes);
        Assert.StartsWith("HTTP/1.1 404 Not Found\r\n", await harness.SendRawAsync(Post(id, LongEcho)));
        Assert.StartsWith("HTTP/1.1 404 Not Found\r\n", await harness.SendAsync("GET", "/chat?id=" + id, SignalRServerHarness.BearerField));
    }

    [TestMethod]
    public async Task AnswerAsync_LongPollingPollsTakingTheRecords_IsNotEndedByMoreThanTheBoundInTotal()
    {
        var harness = new SignalRServerHarness();
        var id = await OpenLongPollingAsync(harness);
        var expected = SignalRHubClient.HandshakeResponse;
        long taken = 0;
        for (var posted = 1; posted <= 15; posted++)
        {
            Assert.StartsWith("HTTP/1.1 200 OK\r\n", await harness.SendRawAsync(Post(id, LongEcho)).WaitAsync(WaitLimit));
            var poll = await harness.SendAsync("GET", "/chat?id=" + id, SignalRServerHarness.BearerField).WaitAsync(WaitLimit);

            var body = SignalRServerHarness.BodyOf(poll);
            Assert.AreEqual(expected + LongEchoAnswer, body);
            taken += body.Length;
            expected = string.Empty;
        }

        Assert.IsGreaterThan(SignalRHubSession.MaxUnsentBytes, taken);
        Assert.AreEqual(1, harness.Connections.Count);
        Assert.DoesNotContain(UntakenRecordsEndNote, harness.Log.Notes);
        await Delete(harness, id);
        await WaitForCountAsync(harness, 0);
    }

    // A Long Polling connection past its handshake, whose handshake response no poll has taken.
    private static async Task<string> OpenLongPollingAsync(SignalRServerHarness harness)
    {
        var id = Negotiate(harness);
        await harness.SendAsync("GET", "/chat?id=" + id, SignalRServerHarness.BearerField);
        await harness.SendRawAsync(Post(id, SignalRHubClient.HandshakeRequest));

        return id;
    }
}
