using System.Security.Cryptography;

namespace Surl.Quic;

/// <summary>The SNI host name the connection reports, as <c>TlsSession.ServerName</c> carries it.</summary>
public sealed partial class QuicServerConnectionTests
{
    [TestMethod]
    public void ServerName_RecordedUpstreamCurlClientHello_IsTheSniName()
    {
        using var key = RSA.Create(2048);

        using var exchange = UnitTestExchange.Completed(key);

        Assert.AreEqual("localhost", exchange.Server.ServerName);
    }

    [TestMethod]
    public void ServerName_ClientHelloWithoutServerNameExtension_IsNull()
    {
        using var key = RSA.Create(2048);
        // The recorded server_name extension's type becomes one no server knows, which keeps the hello's length.
        var withoutSni = UnitTestClientHelloEdits.Replace("0000000e000c000009", "fafa000e000c000009");

        using var exchange = UnitTestExchange.Completed(UnitTestCertificates.Options(key), withoutSni);

        Assert.IsTrue(exchange.Server.IsHandshakeComplete);
        Assert.IsNull(exchange.Server.ServerName);
    }
}
