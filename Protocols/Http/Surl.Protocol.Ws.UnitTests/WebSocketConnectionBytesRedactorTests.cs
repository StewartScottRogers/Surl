using System.Buffers;
using System.Text;
using Surl.Http2;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ws;

/// <summary>What the exchange log may write of a <c>ws</c> or <c>wss</c> connection that may be HTTP/2 (ADR-0182 decision 7).</summary>
[TestClass]
public sealed class WebSocketConnectionBytesRedactorTests
{
    [TestMethod]
    public void Redact_Http1UpgradeHead_MasksTheAuthorizationCredentials()
    {
        var redactor = new WebSocketConnectionBytesRedactor();
        var output = new ArrayBufferWriter<byte>();

        redactor.Redact("GET / HTTP/1.1\r\nAuthorization: Basic c2VjcmV0\r\n\r\n"u8, output);
        redactor.Flush(output);

        var logged = Encoding.ASCII.GetString(output.WrittenSpan);
        Assert.DoesNotContain("c2VjcmV0", logged);
        Assert.Contains("Authorization: ", logged);
    }

    [TestMethod]
    public void Redact_Http1Head_SentInPieces_IsDecidedAtTheFirstDifferingByte()
    {
        var redactor = new WebSocketConnectionBytesRedactor();
        var output = new ArrayBufferWriter<byte>();

        redactor.Redact("G"u8, output);
        redactor.Redact("ET / HTTP/1.1\r\nAuthorization: Basic c2VjcmV0\r\n\r\n"u8, output);
        redactor.Flush(output);

        Assert.DoesNotContain("c2VjcmV0", Encoding.ASCII.GetString(output.WrittenSpan));
    }

    [TestMethod]
    public void Redact_Http1_PassesTheServersBytesAndTheFramesAfterThe101Unchanged()
    {
        var redactor = new WebSocketConnectionBytesRedactor();
        var output = new ArrayBufferWriter<byte>();
        redactor.Redact("GET / HTTP/1.1\r\n\r\n"u8, output);
        var sentOutput = new ArrayBufferWriter<byte>();

        redactor.RedactSent("HTTP/1.1 101 Switching Protocols\r\n\r\n"u8, sentOutput);
        redactor.ObserveSent("HTTP/1.1 101 Switching Protocols\r\n\r\n"u8);
        redactor.Redact("Authorization: x"u8, output);

        Assert.AreEqual("HTTP/1.1 101 Switching Protocols\r\n\r\n", Encoding.ASCII.GetString(sentOutput.WrittenSpan));
        Assert.EndsWith("Authorization: x", Encoding.ASCII.GetString(output.WrittenSpan));
    }

    [TestMethod]
    public void Flush_BeforeAnyDecision_JudgesTheHeldBytesAsHttp1()
    {
        var redactor = new WebSocketConnectionBytesRedactor();
        var output = new ArrayBufferWriter<byte>();
        redactor.Redact("PRI * HTT"u8, output);

        redactor.Flush(output);

        Assert.AreEqual("PRI * HTT", Encoding.ASCII.GetString(output.WrittenSpan));
    }

    [TestMethod]
    public void Redact_Preface_MovesToTheHttp2Redactor_WhichWithholdsTheTunnelsDataBothWays()
    {
        var client = new Http2TestClient();
        var redactor = new WebSocketConnectionBytesRedactor();
        var received = new ArrayBufferWriter<byte>();
        var connect = new Surl.Hpack.HpackHeaderField[]
        {
            new(":method", "CONNECT"), new(":protocol", "websocket"), new(":scheme", "http"), new(":path", "/"), new(":authority", "a"),
        };

        redactor.Redact(Http2TestClient.Concat(Http2TestClient.Preface, Http2TestClient.Settings(), client.Headers(1, connect, endStream: false), Http2TestClient.Data(1, "secret", endStream: false)), received);
        var sent = new ArrayBufferWriter<byte>();
        redactor.ObserveSent("x"u8);
        redactor.RedactSent(Http2TestClient.Data(1, "echoed", endStream: false), sent);
        redactor.Flush(received);

        Assert.DoesNotContain("secret", Encoding.ASCII.GetString(received.WrittenSpan));
        Assert.DoesNotContain("echoed", Encoding.ASCII.GetString(sent.WrittenSpan));
    }
}
