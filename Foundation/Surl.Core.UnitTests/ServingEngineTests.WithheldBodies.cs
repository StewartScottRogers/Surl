using Surl.Hpack;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Qpack;

namespace Surl.Core;

// The decrypted-bytes notes of a stream hold neither request nor response bodies of a path the server claims,
// while the events keep the bytes raw (ADR-0182, amendments 38 and decision 4). Proved with the HTTP/3 redactor.
public sealed partial class ServingEngineTests
{
    private static byte[] ClaimedHeadersFrame()
    {
        var section = new QpackEncoder(HpackStringCoding.Raw).EncodeFieldSection(
            [new QpackFieldLine(":method", "POST"), new QpackFieldLine(":path", "/oauth2/token")]);

        return ShortHttp3Frame(Http3Headers, section);
    }

    [TestMethod]
    public async Task ServeAsync_Http3ClaimedPath_NotesNeitherBodyAndPublishesBothRaw()
    {
        var head = ClaimedHeadersFrame();
        var requestData = ShortHttp3Frame(Http3Data, "client_secret=planted"u8.ToArray());
        var responseData = ShortHttp3Frame(Http3Data, "{\"access_token\":\"tok-planted\"}"u8.ToArray());

        var (notes, published) = await ServeDecryptedReportsAsync(
            sink =>
            {
                sink.Received(ExchangeBytesLayer.Decrypted, 0, head.Concat(requestData).ToArray());
                sink.ReceivedFramePayload(ExchangeBytesLayer.Decrypted, 0, "client_secret=planted"u8);
                sink.Sent(ExchangeBytesLayer.Decrypted, 0, responseData);
                sink.SentFramePayload(ExchangeBytesLayer.Decrypted, 0, "{\"access_token\":\"tok-planted\"}"u8);
            },
            claimsToken: true);

        var logged = string.Concat(notes.Select(System.Text.Encoding.Latin1.GetString));
        Assert.DoesNotContain("planted", logged);
        CollectionAssert.AreEqual(WithheldPayload, notes[1]);
        CollectionAssert.AreEqual(responseData[..2].Concat(WithheldPayload).ToArray(), notes[2]);
        CollectionAssert.AreEqual(WithheldPayload, notes[3]);
        Assert.Contains("tok-planted", System.Text.Encoding.Latin1.GetString(published[3]));
    }

    [TestMethod]
    public async Task ServeAsync_Http3SentBeforeAnythingWasReceived_NotesTheBytesAsSent()
    {
        var data = ShortHttp3Frame(Http3Data, "plain"u8.ToArray());

        var (notes, _) = await ServeDecryptedReportsAsync(sink => sink.Sent(ExchangeBytesLayer.Decrypted, 0, data), claimsToken: true);

        CollectionAssert.AreEqual(data, notes[0]);
    }

    [TestMethod]
    public async Task ServeAsync_Http3SentDecodedHeadersAndStreamlessBytes_AreNotedAsSent()
    {
        var (notes, _) = await ServeDecryptedReportsAsync(
            sink =>
            {
                sink.Sent(ExchangeBytesLayer.Decoded, 0, "x: y"u8);
                sink.Sent(ExchangeBytesLayer.Decrypted, null, "dgram"u8);
            },
            claimsToken: true);

        CollectionAssert.AreEqual("x: y"u8.ToArray(), notes[0]);
        CollectionAssert.AreEqual("dgram"u8.ToArray(), notes[1]);
    }

    [TestMethod]
    public async Task ServeAsync_SentBytesOfAServerThatDoesNotRedact_AreNotedAsSent()
    {
        var logs = new FakeExchangeLogFactory();
        var server = new FakeConnectionProtocolServer(
            (connection, context) =>
            {
                context.DecryptedBytes.Sent(ExchangeBytesLayer.Decrypted, 0, "abc"u8);
                context.DecryptedBytes.SentFramePayload(ExchangeBytesLayer.Decrypted, 0, "def"u8);
                return Task.CompletedTask;
            },
            "http");

        await ServeOneAsync(server, logs, new SurlEventStream(new ManualTimeProvider()), new InMemoryConnection([]));

        var notes = logs.LogOf(1).Entries.Select(entry => entry.Text).Where(text => text.Contains(" bytes sent", StringComparison.Ordinal)).ToArray();
        Assert.HasCount(2, notes);
        StringAssert.EndsWith(notes[1], "3 bytes: " + Convert.ToHexString("def"u8));
    }

    [TestMethod]
    public async Task ServeAsync_SentBytesOfAServerWhoseRedactorDoesNotRewriteSentBytes_AreNotedAsSent()
    {
        var logs = new FakeExchangeLogFactory();
        var server = new FakeRedactingConnectionServer(
            (connection, context) =>
            {
                context.DecryptedBytes.Sent(ExchangeBytesLayer.Decrypted, 0, "secret"u8);
                return Task.CompletedTask;
            },
            "http");

        await ServeOneAsync(server, logs, new SurlEventStream(new ManualTimeProvider()), new InMemoryConnection([]));

        var note = logs.LogOf(1).Entries.Select(entry => entry.Text).Single(text => text.Contains(" bytes sent", StringComparison.Ordinal));
        StringAssert.EndsWith(note, Convert.ToHexString("secret"u8));
    }
}
