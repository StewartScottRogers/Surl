namespace Surl.Api;

// BL-2720: SurlServerOptions.EventStreams adds no word; it is applied in process (ADR-0220 decision 11).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_EventStreams_AddNoWord()
    {
        var without = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.EventStreams = [new SurlSseStream("/events", "data: x\n\n")];

        var with = SurlServerArguments.Compose(options);

        CollectionAssert.AreEqual(without.ToList(), with.ToList());
    }

    [TestMethod]
    public void ThrowIfMisused_ANullEventStreamOrANullPathOrText_IsAnArgumentException()
    {
        foreach (var stream in new SurlSseStream?[] { null, new SurlSseStream(null!), new SurlSseStream("/events", null!) })
        {
            var options = ApiTestSeams.Options(HttpListenUrl);
            options.EventStreams = [stream!];

            Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));
        }
    }

    [TestMethod]
    public void EventStreams_AssignedNull_IsEmpty()
    {
        var options = new SurlServerOptions { EventStreams = null! };

        Assert.IsEmpty(options.EventStreams);
    }
}
