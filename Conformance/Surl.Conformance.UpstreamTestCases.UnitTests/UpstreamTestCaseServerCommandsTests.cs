using Surl.Extended.Protocol.DnsQuery;
using Surl.LineProtocol;
using Surl.Protocol.Ftp;
using Surl.Protocol.Gopher;
using Surl.Protocol.Http;
using Surl.Protocol.HttpProxy;
using Surl.Protocol.Mqtt;
using Surl.Protocol.Socks;
using Surl.Protocol.Tftp;

namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseServerCommandsTests
{
    [TestMethod]
    [DataRow("http", "auth_required", true)]
    [DataRow("http-ipv6", "idle", true)]
    [DataRow("http/2", "Testnum", true)]
    [DataRow("http/2", "upgrade", true)]
    [DataRow("http/3", "Testnum", true)]
    [DataRow("http/3", "upgrade", true)]
    [DataRow("https", "skip:", true)]
    [DataRow("https-mtls", "writedelay:", true)]
    [DataRow("http", "upgrade", true)]
    [DataRow("https", "upgrade", true)]
    [DataRow("http", "connection-monitor", true)]
    [DataRow("http", "skip", false)]
    [DataRow("http", "postcmd", true)]
    [DataRow("https", "postcmd", true)]
    [DataRow("ftp", "postcmd", false)]
    [DataRow("ftp", "REPLY", true)]
    [DataRow("ftp-ipv6", "COUNT", true)]
    [DataRow("ftps", "RETRSIZE", true)]
    [DataRow("ftp", "DELAY", true)]
    [DataRow("ftp-ipv6", "SLOWDOWN", true)]
    [DataRow("ftps", "SLOWDOWNDATA", true)]
    [DataRow("ftp", "RETRWEIRDO", true)]
    [DataRow("ftp", "PASVBADIP", true)]
    [DataRow("ftps", "NODATACONN425", true)]
    [DataRow("ftp", "NODATACONN421", true)]
    [DataRow("ftp", "NODATACONN150", true)]
    [DataRow("ftp", "NODATACONN", false)]
    [DataRow("ftp", "idle", false)]
    [DataRow("smtp", "REPLY", true)]
    [DataRow("imap", "POSTFETCH", true)]
    [DataRow("pop3", "CAPA", true)]
    [DataRow("pop3", "SLOWDOWN", true)]
    [DataRow("imap", "SLOWDOWN", false)]
    [DataRow("smtp", "SLOWDOWN", false)]
    [DataRow("pop3", "DELAY", false)]
    [DataRow("imaps", "REPLY", false)]
    [DataRow("rtsp", "idle", false)]
    [DataRow("rtsp", "rtp:", true)]
    [DataRow("rtsp", "Testnum", true)]
    [DataRow("tftp", "writedelay:", true)]
    [DataRow("tftp", "Testnum", true)]
    [DataRow("tftp", "REPLY", false)]
    [DataRow("mqtt", "error-CONNACK", true)]
    [DataRow("mqtts", "remlen-CONNACK", true)]
    [DataRow("mqtt", "PINGRESP-as-CONNACK", true)]
    [DataRow("mqtt", "short-PUBLISH", true)]
    [DataRow("mqtts", "PUBLISH-before-SUBACK", true)]
    [DataRow("mqtt", "DISCONNECT-malformed", true)]
    [DataRow("mqtt", "excessive-remaining", true)]
    [DataRow("mqtt", "REPLY", false)]
    [DataRow("gopher", "Testnum", false)]
    [DataRow("dict", "Testnum", false)]
    [DataRow("telnet", "Testnum", false)]
    [DataRow("scp", "Testnum", false)]
    [DataRow("sftp", "REPLY", false)]
    [DataRow("smb", "Testnum", false)]
    public void IsSupported_TheServerHalfsTable_SaysWhichCommandsItImplements(string server, string command, bool expected)
    {
        var supported = UpstreamTestCaseServerCommands.IsSupported(server, command);

        Assert.AreEqual(expected, supported);
    }

    [TestMethod]
    public void Http_IsTheCommandsTheHttpServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Http.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(HttpUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    public void Ftp_IsTheCommandsTheFtpServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Ftp.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(FtpUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    public void Tftp_IsTheCommandsTheTftpServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Tftp.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(TftpUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    public void None_IsTheCommandsTheGopherServerHalfAccepts()
    {
        Assert.IsEmpty(UpstreamTestCaseServerCommands.None);
        Assert.IsEmpty(GopherUpstreamTestCaseReplies.SupportedServerCommands);
    }

    [TestMethod]
    public void Mqtt_IsTheCommandsTheMqttServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Mqtt.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(MqttUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    public void Rtsp_IsTheCommandsTheRtspServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Rtsp.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(Surl.Protocol.Rtsp.RtspUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    public void HttpProxy_IsTheCommandsTheProxyServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.HttpProxy.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(HttpProxyUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    [DataRow("http-proxy", "Testnum", true)]
    [DataRow("https-proxy", "Testnum", true)]
    [DataRow("http-proxy", "connection-monitor", true)]
    [DataRow("https-proxy", "connection-monitor", true)]
    [DataRow("http-proxy", "swsclose", false)]
    [DataRow("https-proxy", "idle", false)]
    public void IsSupported_ProxyRows_AcceptTestnumAndConnectionMonitor(string server, string command, bool expected)
    {
        Assert.AreEqual(expected, UpstreamTestCaseServerCommands.IsSupported(server, command));
    }

    [TestMethod]
    public void Dns_IsTestnumAndTheLineNamesTheDnsServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Dns.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(
            DnsQueryUpstreamTestCaseReplies.SupportedLineNames.Append("Testnum").Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    [DataRow("dns", "A", true)]
    [DataRow("dns", "AAAA", true)]
    [DataRow("dns", "Testnum", true)]
    [DataRow("dns", "HTTPS", false)]
    [DataRow("dns", "Delay-A", false)]
    public void IsSupported_DnsRow_AcceptsTheDnsLineNames(string server, string command, bool expected)
    {
        Assert.AreEqual(expected, UpstreamTestCaseServerCommands.IsSupported(server, command));
    }

    [TestMethod]
    public void Socks_IsTheCommandsTheSocksServerHalfAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Socks.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(SocksUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    [DataRow("socks4", "response", true)]
    [DataRow("socks5", "backendport", true)]
    [DataRow("socks5unix", "method", true)]
    [DataRow("socks5", "reply", false)]
    public void IsSupported_SocksRows_AcceptTheSocksCommands(string server, string command, bool expected)
    {
        Assert.AreEqual(expected, UpstreamTestCaseServerCommands.IsSupported(server, command));
    }

    [TestMethod]
    public void Mail_IsTheCommandsTheMailServerHalvesAcceptButSlowdown()
    {
        var table = UpstreamTestCaseServerCommands.Mail.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(MailUpstreamTestCaseReplies.SupportedServerCommands.Where(command => command != "SLOWDOWN").Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    public void Pop3_IsEveryCommandTheMailReplyReadingAccepts()
    {
        var table = UpstreamTestCaseServerCommands.Pop3.Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(MailUpstreamTestCaseReplies.SupportedServerCommands.Order(StringComparer.Ordinal).ToArray(), table);
    }

    [TestMethod]
    public void IsSupported_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseServerCommands.IsSupported(null!, "idle"));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseServerCommands.IsSupported("http", null!));
    }
}
