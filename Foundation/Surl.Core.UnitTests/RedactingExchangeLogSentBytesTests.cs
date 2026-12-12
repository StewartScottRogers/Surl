using System.Buffers;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// Sent bytes go through a redactor that rewrites them, and are logged as sent for one that does not (ADR-0182, amendment 38).
/// </summary>
[TestClass]
public sealed class RedactingExchangeLogSentBytesTests
{
    [TestMethod]
    public void BytesSent_ARedactorThatRewritesSentBytes_LogsWhatItWritesAfterObservingTheBytes()
    {
        var inner = new RecordingExchangeLog();
        var redactor = new SentRewritingRedactor();
        var log = new RedactingExchangeLog(inner, redactor);

        log.BytesSent("token=abc"u8);

        Assert.AreEqual("token=****", Encoding.ASCII.GetString(inner.Entries.Single(entry => entry.Kind == ExchangeLogEntryKind.BytesSent).Bytes.ToArray()));
        Assert.AreEqual(1, redactor.Observed);
    }

    [TestMethod]
    public void BytesSent_ARedactorThatWritesNothing_LogsNothing()
    {
        var inner = new RecordingExchangeLog();
        var log = new RedactingExchangeLog(inner, new SentRewritingRedactor());

        log.BytesSent("drop"u8);

        Assert.IsEmpty(inner.Entries);
    }

    [TestMethod]
    public void BytesSent_ARedactorThatOnlyObservesSentBytes_LogsThemAsSent()
    {
        var inner = new RecordingExchangeLog();
        var log = new RedactingExchangeLog(inner, new ObservingOnlyRedactor());

        log.BytesSent("token=abc"u8);

        Assert.AreEqual("token=abc", Encoding.ASCII.GetString(inner.Entries.Single().Bytes.ToArray()));
    }

    private sealed class SentRewritingRedactor : ISentBytesRedactor
    {
        public int Observed { get; private set; }

        public void Redact(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output) => output.Write(received);

        public void ObserveSent(ReadOnlySpan<byte> sent) => Observed++;

        public void RedactSent(ReadOnlySpan<byte> sent, ArrayBufferWriter<byte> output)
        {
            if (!sent.SequenceEqual("drop"u8))
            {
                output.Write(Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(sent).Replace("abc", "****", StringComparison.Ordinal)));
            }
        }

        public void Flush(ArrayBufferWriter<byte> output)
        {
        }
    }

    private sealed class ObservingOnlyRedactor : IReceivedBytesRedactor
    {
        public void Redact(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output) => output.Write(received);

        public void ObserveSent(ReadOnlySpan<byte> sent)
        {
        }

        public void Flush(ArrayBufferWriter<byte> output)
        {
        }
    }
}
