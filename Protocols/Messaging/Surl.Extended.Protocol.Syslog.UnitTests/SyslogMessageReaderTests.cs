using System.Text;

namespace Surl.Extended.Protocol.Syslog;

[TestClass]
public sealed class SyslogMessageReaderTests
{
    [TestMethod]
    [DataRow(SpecificationCases.S1, 48)]
    [DataRow(SpecificationCases.S2, 59)]
    [DataRow(SpecificationCases.S3, 81)]
    [DataRow(SpecificationCases.S4, 48)]
    [DataRow(SpecificationCases.S5First, 46)]
    [DataRow(SpecificationCases.S5Second, 46)]
    [DataRow(SpecificationCases.S6, 42)]
    public void SpecificationCases_HaveTheByteCountsTheSpecificationStates(string message, int byteCount) =>
        Assert.AreEqual(byteCount, Encoding.UTF8.GetByteCount(message));

    [TestMethod]
    [DataRow(SpecificationCases.S1, 1, 5, "curl", null, null, null, "hello", "syslog/user/notice")]
    [DataRow(SpecificationCases.S2, 16, 3, "backup", "42", "DISK", null, "disk full", "syslog/local0/error")]
    [DataRow(SpecificationCases.S3, 1, 5, "curl", null, null, "[order@32473 id=\"7\" note=\"a\\]b\"]", "shipped", "syslog/user/notice")]
    [DataRow(SpecificationCases.S4, 1, 5, "curl", null, null, null, "café", "syslog/user/notice")]
    [DataRow(SpecificationCases.S5First, 1, 5, "curl", null, null, null, "one", "syslog/user/notice")]
    [DataRow(SpecificationCases.S5Second, 1, 5, "curl", null, null, null, "two", "syslog/user/notice")]
    [DataRow(SpecificationCases.S6, 1, 5, "curl", null, null, null, null, "syslog/user/notice")]
    public void Read_SpecificationCaseInRfc5424_ReadsEveryField(
        string text, int facility, int severity, string appName, string? processId, string? messageId,
        string? structuredData, string? messageText, string topic)
    {
        var bytes = Encoding.UTF8.GetBytes(text);

        var message = SyslogMessageReader.Read(bytes);

        Assert.AreEqual(SyslogMessageFormat.Rfc5424, message.Format);
        Assert.AreEqual(facility, message.Facility);
        Assert.AreEqual(severity, message.Severity);
        Assert.AreEqual("2026-12-25T10:00:00Z", message.Timestamp);
        Assert.AreEqual("web1", message.HostName);
        Assert.AreEqual(appName, message.AppName);
        Assert.AreEqual(processId, message.ProcessId);
        Assert.AreEqual(messageId, message.MessageId);
        Assert.AreEqual(structuredData, message.StructuredData);
        Assert.AreEqual(messageText, TextOf(message));
        Assert.IsNull(message.MalformedReason);
        Assert.AreEqual(topic, message.Topic);
        CollectionAssert.AreEqual(bytes, message.Bytes.ToArray());
    }

    [TestMethod]
    public void Read_SpecificationCaseR1_ReadsBsdFields()
    {
        var message = Read(SpecificationCases.R1);

        Assert.AreEqual(SyslogMessageFormat.Bsd, message.Format);
        Assert.AreEqual(4, message.Facility);
        Assert.AreEqual(2, message.Severity);
        Assert.AreEqual("Oct 11 22:14:15", message.Timestamp);
        Assert.AreEqual("mymachine", message.HostName);
        Assert.AreEqual("su", message.AppName);
        Assert.IsNull(message.ProcessId);
        Assert.IsNull(message.MessageId);
        Assert.IsNull(message.StructuredData);
        Assert.AreEqual(": 'su root' failed for lonvick on /dev/pts/8", TextOf(message));
        Assert.AreEqual("syslog/auth/crit", message.Topic);
    }

    [TestMethod]
    [DataRow(SpecificationCases.R3, "no priority")]
    [DataRow(SpecificationCases.R4, "priority over 191")]
    [DataRow("", "empty message")]
    [DataRow("<", "no priority")]
    [DataRow("<>x", "no priority")]
    [DataRow("<13", "no priority")]
    [DataRow("<1234>x", "no priority")]
    [DataRow("<1a>x", "no priority")]
    [DataRow("<013>x", "priority with a leading zero")]
    [DataRow("<00>x", "priority with a leading zero")]
    public void Read_NoValidPriority_IsMalformedAndKeepsTheBytes(string text, string reason)
    {
        var message = Read(text);

        Assert.AreEqual(SyslogMessageFormat.Malformed, message.Format);
        Assert.AreEqual(reason, message.MalformedReason);
        Assert.IsNull(message.Facility);
        Assert.IsNull(message.Severity);
        Assert.AreEqual("syslog/malformed", message.Topic);
        Assert.AreEqual(text, Encoding.UTF8.GetString(message.Bytes.Span));
    }

    [TestMethod]
    [DataRow(0, "syslog/kern/emerg")]
    [DataRow(9, "syslog/user/alert")]
    [DataRow(18, "syslog/mail/crit")]
    [DataRow(27, "syslog/daemon/error")]
    [DataRow(36, "syslog/auth/warning")]
    [DataRow(45, "syslog/syslog/notice")]
    [DataRow(54, "syslog/lpr/info")]
    [DataRow(63, "syslog/news/debug")]
    [DataRow(64, "syslog/uucp/emerg")]
    [DataRow(72, "syslog/cron/emerg")]
    [DataRow(80, "syslog/authpriv/emerg")]
    [DataRow(88, "syslog/ftp/emerg")]
    [DataRow(96, "syslog/12/emerg")]
    [DataRow(104, "syslog/13/emerg")]
    [DataRow(112, "syslog/14/emerg")]
    [DataRow(120, "syslog/15/emerg")]
    [DataRow(128, "syslog/local0/emerg")]
    [DataRow(136, "syslog/local1/emerg")]
    [DataRow(144, "syslog/local2/emerg")]
    [DataRow(152, "syslog/local3/emerg")]
    [DataRow(160, "syslog/local4/emerg")]
    [DataRow(168, "syslog/local5/emerg")]
    [DataRow(176, "syslog/local6/emerg")]
    [DataRow(191, "syslog/local7/debug")]
    public void Read_Priority_NamesTheTopic(int priority, string topic) =>
        Assert.AreEqual(topic, Read($"<{priority}>x").Topic);

    [TestMethod]
    [DataRow("2003-10-11T22:14:15.003Z")]
    [DataRow("2003-08-24T05:14:15.000003-07:00")]
    [DataRow("2024-02-29T23:59:59+23:59")]
    [DataRow("0000-02-29T00:00:00Z")]
    public void Read_Rfc5424Timestamp_IsKeptAsSent(string timestamp)
    {
        var message = Read($"<13>1 {timestamp} h a p m -");

        Assert.AreEqual(SyslogMessageFormat.Rfc5424, message.Format);
        Assert.AreEqual(timestamp, message.Timestamp);
    }

    [TestMethod]
    public void Read_EveryNilHeaderField_IsAbsent()
    {
        var message = Read("<13>1 - - - - - -");

        Assert.AreEqual(SyslogMessageFormat.Rfc5424, message.Format);
        Assert.IsNull(message.Timestamp);
        Assert.IsNull(message.HostName);
        Assert.IsNull(message.AppName);
        Assert.IsNull(message.ProcessId);
        Assert.IsNull(message.MessageId);
        Assert.IsNull(message.StructuredData);
        Assert.IsNull(message.Text);
    }

    [TestMethod]
    [DataRow("<13>1 ", "bad timestamp")]
    [DataRow("<13>1 -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25 h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-13-01T00:00:00Z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-02-29T00:00:00Z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-00T00:00:00Z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T24:00:00Z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T23:59:60Z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00.1234567Z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25t10:00:00z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00 h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00.Z h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00.123456 h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00+24:00 h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00-00:60 h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00*00:00 h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00+0a:00 h a p m -", "bad timestamp")]
    [DataRow("<13>1 2026-12-25T10:00:00+01:000 h a p m -", "bad timestamp")]
    [DataRow("<13>1 -  a p m -", "bad host name")]
    [DataRow("<13>1 - h\u0007 a p m -", "bad host name")]
    [DataRow("<13>1 - h é p m -", "bad app name")]
    [DataRow("<13>1 - h a", "bad app name")]
    [DataRow("<13>1 - h a p", "bad process ID")]
    [DataRow("<13>1 - h a p m", "bad message ID")]
    [DataRow("<13>1 - h a p m ", "bad structured data")]
    [DataRow("<13>1 - h a p m x", "bad structured data")]
    [DataRow("<13>1 - h a p m -x", "bad structured data")]
    [DataRow("<13>1 - h a p m [", "bad structured data")]
    [DataRow("<13>1 - h a p m []", "bad structured data")]
    [DataRow("<13>1 - h a p m [id", "bad structured data")]
    [DataRow("<13>1 - h a p m [id]x", "bad structured data")]
    [DataRow("<13>1 - h a p m [id ]", "bad structured data")]
    [DataRow("<13>1 - h a p m [id n]", "bad structured data")]
    [DataRow("<13>1 - h a p m [id n=v]", "bad structured data")]
    [DataRow("<13>1 - h a p m [id n=\"v]", "bad structured data")]
    [DataRow("<13>1 - h a p m [id n=\"v\\", "bad structured data")]
    [DataRow("<13>1 - h a p m [id n=\"a]b\"]", "bad structured data")]
    [DataRow("<13>1 - h a p m [abcdefghijklmnopqrstuvwxyz1234567]", "bad structured data")]
    [DataRow("<13>1 - h a p m [id][id]", "structured data ID repeated")]
    public void Read_Rfc5424BrokenHeaderOrStructuredData_IsMalformedWithTheReason(string text, string reason)
    {
        var message = Read(text);

        Assert.AreEqual(SyslogMessageFormat.Malformed, message.Format);
        Assert.AreEqual(reason, message.MalformedReason);
        Assert.AreEqual("syslog/malformed", message.Topic);
    }

    [TestMethod]
    [DataRow("h", 255, "bad host name")]
    [DataRow("a", 48, "bad app name")]
    [DataRow("p", 128, "bad process ID")]
    [DataRow("m", 32, "bad message ID")]
    public void Read_Rfc5424HeaderField_IsAcceptedAtItsLongestAndRefusedPastIt(string field, int longest, string reason)
    {
        string With(int length) => "<13>1 - " + string.Join(
            ' ', new[] { "h", "a", "p", "m" }.Select(name => name == field ? new string('x', length) : name)) + " -";

        Assert.AreEqual(SyslogMessageFormat.Rfc5424, Read(With(longest)).Format);
        Assert.AreEqual(reason, Read(With(longest + 1)).MalformedReason);
    }

    [TestMethod]
    public void Read_StructuredDataValueNotUtf8_IsMalformed()
    {
        byte[] bytes = [.. "<13>1 - h a p m [id n=\""u8, 0xC3, .. "\"]"u8];

        var message = SyslogMessageReader.Read(bytes);

        Assert.AreEqual("bad structured data", message.MalformedReason);
    }

    [TestMethod]
    [DataRow("[id n=\"a\\\"b\\\\c\"]")]
    [DataRow("[id n=\"a\\qb\" n=\"\"]")]
    [DataRow("[a][b@32473 x=\"é\"]")]
    public void Read_Rfc5424StructuredData_IsKeptAsSent(string structuredData)
    {
        var message = Read($"<13>1 - h a p m {structuredData} after");

        Assert.AreEqual(structuredData, message.StructuredData);
        Assert.AreEqual("after", TextOf(message));
    }

    [TestMethod]
    public void Read_Rfc5424MessageWithBomAndBytesThatAreNotUtf8_KeepsThem()
    {
        byte[] text = [0xEF, 0xBB, 0xBF, 0xFF, 0x00, 0x0A];
        byte[] bytes = [.. "<13>1 - - - - - - "u8, .. text];

        var message = SyslogMessageReader.Read(bytes);

        Assert.AreEqual(SyslogMessageFormat.Rfc5424, message.Format);
        CollectionAssert.AreEqual(text, message.Text!.Value.ToArray());
    }

    [TestMethod]
    public void Read_Rfc5424MessageEndingInASpace_HasEmptyText() =>
        Assert.AreEqual(string.Empty, TextOf(Read("<13>1 - - - - - - ")));

    [TestMethod]
    public void Read_Rfc5424MessageOf2048Bytes_IsAccepted()
    {
        var text = "<13>1 - - - - - - " + new string('x', 2030);

        Assert.HasCount(2048, text);
        Assert.AreEqual(SyslogMessageFormat.Rfc5424, Read(text).Format);
    }

    [TestMethod]
    [DataRow("<13>Aug  7 01:02:03 host app[1]: x", "Aug  7 01:02:03", "host", "app", "[1]: x")]
    [DataRow("<13>Dec 31 23:59:59 10.0.0.1 tag text", "Dec 31 23:59:59", "10.0.0.1", "tag", " text")]
    [DataRow("<13>Jan 10 00:00:00 h : x", "Jan 10 00:00:00", "h", null, ": x")]
    [DataRow("<13>Jan 10 00:00:00 h ", "Jan 10 00:00:00", "h", null, "")]
    [DataRow("<13>Jan 10 00:00:00 h abcdefghijklmnopqrstuvwxyz123456:", "Jan 10 00:00:00", "h", "abcdefghijklmnopqrstuvwxyz123456", ":")]
    [DataRow("<13>Jan 10 00:00:00 h abcdefghijklmnopqrstuvwxyz1234567:", "Jan 10 00:00:00", "h", null, "abcdefghijklmnopqrstuvwxyz1234567:")]
    public void Read_BsdHeader_GivesTimeHostAndTag(string text, string time, string host, string? tag, string rest)
    {
        var message = Read(text);

        Assert.AreEqual(SyslogMessageFormat.Bsd, message.Format);
        Assert.AreEqual(time, message.Timestamp);
        Assert.AreEqual(host, message.HostName);
        Assert.AreEqual(tag, message.AppName);
        Assert.AreEqual(rest, TextOf(message));
    }

    [TestMethod]
    [DataRow("<13>")]
    [DataRow("<13>x")]
    [DataRow("<13>1")]
    [DataRow("<13>2 - - - - - -")]
    [DataRow("<13>Aug 07 01:02:03 host x")]
    [DataRow("<13>aug  7 01:02:03 host x")]
    [DataRow("<13>Aug 32 01:02:03 host x")]
    [DataRow("<13>Aug  7 24:02:03 host x")]
    [DataRow("<13>Aug  0 01:02:03 host x")]
    [DataRow("<13>Aug  a 01:02:03 host x")]
    [DataRow("<13>Aug 4  01:02:03 host x")]
    [DataRow("<13>Aug 1x 01:02:03 host x")]
    [DataRow("<13>Aug x1 01:02:03 host x")]
    [DataRow("<13>Aug  7 01:02:03")]
    [DataRow("<13>Aug  7 01:02:03 host")]
    [DataRow("<13>Aug  7 01:02:03  x")]
    [DataRow("<13>Aug  7 01:02:03 hé x")]
    public void Read_OtherPriorityWithoutABsdHeader_IsBsdTextWithNoFields(string text)
    {
        var message = Read(text);

        Assert.AreEqual(SyslogMessageFormat.Bsd, message.Format);
        Assert.IsNull(message.Timestamp);
        Assert.IsNull(message.HostName);
        Assert.IsNull(message.AppName);
        Assert.AreEqual(text[4..], TextOf(message));
        Assert.AreEqual("syslog/user/notice", message.Topic);
    }

    [TestMethod]
    public void Read_EveryPrefixOfEveryCase_NeverThrowsAndKeepsTheBytes()
    {
        string[] cases = [SpecificationCases.S1, SpecificationCases.S2, SpecificationCases.S3, SpecificationCases.S4, SpecificationCases.R1];
        foreach (var bytes in cases.Select(Encoding.UTF8.GetBytes))
        {
            for (var length = 0; length <= bytes.Length; length++)
            {
                Assert.AreEqual(length, SyslogMessageReader.Read(bytes.AsMemory(0, length)).Bytes.Length);
            }
        }
    }

    [TestMethod]
    public void Read_RandomBytes_NeverThrows()
    {
        var random = new Random(232);
        byte[] prefix = [.. "<13>1 - h a p m ["u8];
        for (var round = 0; round < 2000; round++)
        {
            var bytes = new byte[random.Next(40)];
            random.NextBytes(bytes);

            Assert.IsNotNull(SyslogMessageReader.Read(bytes).Topic);
            Assert.IsNotNull(SyslogMessageReader.Read((byte[])[.. prefix, .. bytes]).Topic);
        }
    }

    private static SyslogMessage Read(string text) => SyslogMessageReader.Read(Encoding.UTF8.GetBytes(text));

    private static string? TextOf(SyslogMessage message) =>
        message.Text is { } text ? Encoding.UTF8.GetString(text.Span) : null;
}
