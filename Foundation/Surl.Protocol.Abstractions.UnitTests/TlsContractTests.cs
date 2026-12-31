using System.Net.Security;
using System.Security.Authentication;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class TlsContractTests
{
    [TestMethod]
    public void TlsSession_EchNotSet_IsNotOfferedWithNoOuterName()
    {
        var session = new TlsSession(SslProtocols.Tls13, TlsCipherSuite.TLS_AES_128_GCM_SHA256, null, "localhost", null);

        Assert.AreEqual(TlsEchOutcome.NotOffered, session.EchOutcome);
        Assert.IsNull(session.EchOuterServerName);
    }

    [TestMethod]
    [DataRow("https")]
    [DataRow("wss")]
    [DataRow("ftps")]
    [DataRow("imaps")]
    [DataRow("pop3s")]
    [DataRow("smtps")]
    [DataRow("ldaps")]
    [DataRow("gophers")]
    [DataRow("mqtts")]
    [DataRow("smbs")]
    [DataRow("s3", DisplayName = "The extended s3 is HTTPS (ADR-0108, decision 5)")]
    [DataRow("oci", DisplayName = "The extended oci is HTTPS by default (ADR-0115, decision 6)")]
    [DataRow("mcps", DisplayName = "The extended mcps is MCP over implicit TLS (ADR-0111, decision 4)")]
    [DataRow("amqps", DisplayName = "The extended amqps is AMQP 0-9-1 over implicit TLS (ADR-0112, decision 8)")]
    [DataRow("mqtt5s", DisplayName = "The extended mqtt5s is MQTT 5.0 over implicit TLS (ADR-0093, decision 7)")]
    [DataRow("gs", DisplayName = "The extended gs is Google Cloud Storage over HTTPS (ADR-0110, decision 5)")]
    [DataRow("az", DisplayName = "The extended az is Azure Storage over HTTPS (ADR-0109, decision 6)")]
    [DataRow("abfss", DisplayName = "The extended abfss is Azure Data Lake over HTTPS (ADR-0109, decision 6)")]
    [DataRow("signalrs", DisplayName = "The extended signalrs is SignalR inside TLS (ADR-0119, decision 0)")]
    [DataRow("rediss", DisplayName = "The extended rediss is RESP inside TLS (ADR-0106, decision 7)")]
    [DataRow("socketios", DisplayName = "The extended socketios is Socket.IO inside TLS (ADR-0120)")]
    [DataRow("xmpps", DisplayName = "The extended xmpps is XMPP with direct TLS (XEP-0368)")]
    [DataRow("amqp1s", DisplayName = "The extended amqp1s is AMQP 1.0 behind implicit TLS (ADR-0107, decision 7)")]
    [DataRow("grpcs", DisplayName = "The extended grpcs is gRPC over implicit TLS (ADR-0116, decision 0)")]
    [DataRow("kafkas", DisplayName = "The extended kafkas is Kafka inside TLS from the first byte (ADR-0105, decision 7)")]
    [DataRow("masque", DisplayName = "The extended masque is the HTTP/1.1 Upgrade of MASQUE over TLS beside HTTP/3 on UDP (RFC 9298 section 3.3, ADR-0216, BL-2914)")]
    [DataRow("syslogs", DisplayName = "The extended syslogs is syslog over TLS from the first byte (ADR-0232, decision 2)")]
    [DataRow("memcacheds", DisplayName = "The extended memcacheds is memcached inside TLS from the first byte (ADR-0234, decision 1)")]
    [DataRow("HTTPS")]
    public void IsImplicitTls_ImplicitTlsScheme_IsTrue(string scheme)
    {
        Assert.IsTrue(TlsSchemes.IsImplicitTls(scheme));
    }

    [TestMethod]
    [DataRow("http")]
    [DataRow("ws")]
    [DataRow("ftp")]
    [DataRow("imap")]
    [DataRow("pop3")]
    [DataRow("smtp")]
    [DataRow("ldap")]
    [DataRow("gopher")]
    [DataRow("mqtt")]
    [DataRow("smb")]
    [DataRow("abfs")]
    [DataRow("tftp")]
    [DataRow("syslog")]
    [DataRow("signalr", DisplayName = "The extended signalr is plain HTTP (ADR-0119, decision 0)")]
    [DataRow("redis", DisplayName = "The extended redis is RESP in plain text (ADR-0106, decision 7)")]
    [DataRow("memcached", DisplayName = "The extended memcached is plain text (ADR-0234, decision 1)")]
    [DataRow("socketio", DisplayName = "The extended socketio is plain HTTP (ADR-0120)")]
    [DataRow("amqp1")]
    [DataRow("kafka", DisplayName = "The extended kafka is the Kafka wire protocol in plain text (ADR-0105, decision 7)")]
    [DataRow("")]
    public void IsImplicitTls_PlaintextOrUpgradeScheme_IsFalse(string scheme)
    {
        Assert.IsFalse(TlsSchemes.IsImplicitTls(scheme));
    }

    [TestMethod]
    public void IsImplicitTls_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TlsSchemes.IsImplicitTls(null!));
    }

    [TestMethod]
    public void TlsHandshakeException_KeepsMessageAndInnerException_AndIsAnIOException()
    {
        var inner = new AuthenticationException("alert");

        var exception = new TlsHandshakeException("alert", inner);

        Assert.AreEqual("alert", exception.Message);
        Assert.AreSame(inner, exception.InnerException);
        Assert.IsInstanceOfType<IOException>(exception);
    }

    [TestMethod]
    public void TlsSession_KeepsEveryMember_AndComparesByValue()
    {
        var session = new TlsSession(SslProtocols.Tls13, TlsCipherSuite.TLS_AES_256_GCM_SHA384, "http/1.1", "localhost", null);

        Assert.AreEqual(SslProtocols.Tls13, session.Protocol);
        Assert.AreEqual(TlsCipherSuite.TLS_AES_256_GCM_SHA384, session.CipherSuite);
        Assert.AreEqual("http/1.1", session.ApplicationProtocol);
        Assert.AreEqual("localhost", session.ServerName);
        Assert.IsNull(session.ClientCertificate);
        Assert.IsNull(session.SrpUserName);
        Assert.AreEqual(session with { }, session);
    }

    [TestMethod]
    public void TlsSession_WithSrpUserName_KeepsItAndComparesByIt()
    {
        var session = new TlsSession(SslProtocols.Tls12, TlsCipherSuite.TLS_SRP_SHA_WITH_AES_256_CBC_SHA, null, null, null) { SrpUserName = "jsmith" };

        Assert.AreEqual("jsmith", session.SrpUserName);
        Assert.AreNotEqual(session with { SrpUserName = null }, session);
    }
}
