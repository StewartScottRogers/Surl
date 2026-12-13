namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class ListenUrlTests
{
    [TestMethod]
    public void Equals_SameSchemeHostAndPort_AreEqual()
    {
        var first = new ListenUrl("http", "127.0.0.1", 8080);
        var second = new ListenUrl("http", "127.0.0.1", 8080);

        var equal = first == second;

        Assert.IsTrue(equal);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
    }

    [TestMethod]
    [DataRow("https", "127.0.0.1", 8080)]
    [DataRow("http", "::1", 8080)]
    [DataRow("http", "127.0.0.1", 8081)]
    public void Equals_DifferentSchemeHostOrPort_AreNotEqual(string scheme, string host, int port)
    {
        var first = new ListenUrl("http", "127.0.0.1", 8080);
        var second = new ListenUrl(scheme, host, port);

        var equal = first == second;

        Assert.IsFalse(equal);
    }

    [TestMethod]
    public void UnixSocket_NewListenUrl_IsNull()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80);

        var unixSocket = listenUrl.UnixSocket;

        Assert.IsNull(unixSocket);
    }

    [TestMethod]
    public void UnixSocket_Set_KeepsHostAndPortAndTakesPartInEquality()
    {
        var address = new UnixSocketAddress("/tmp/surl.sock", false);

        var listenUrl = new ListenUrl("http", "localhost", 80) { UnixSocket = address };

        Assert.AreSame(address, listenUrl.UnixSocket);
        Assert.AreEqual("localhost", listenUrl.Host);
        Assert.IsNull(listenUrl.BoundPort);
        Assert.AreNotEqual(new ListenUrl("http", "localhost", 80), listenUrl);
    }

    [TestMethod]
    public void NamedPipe_NewListenUrl_IsNull()
    {
        Assert.IsNull(new ListenUrl("http", "localhost", 80).NamedPipe);
    }

    [TestMethod]
    public void NamedPipe_Set_KeepsHostAndPortAndTakesPartInEquality()
    {
        var address = new NamedPipeAddress("surl-test");

        var listenUrl = new ListenUrl("http", "localhost", 80) { NamedPipe = address };

        Assert.AreSame(address, listenUrl.NamedPipe);
        Assert.AreEqual("localhost", listenUrl.Host);
        Assert.IsNull(listenUrl.BoundPort);
        Assert.AreNotEqual(new ListenUrl("http", "localhost", 80), listenUrl);
    }

    [TestMethod]
    public void VmSocket_NewListenUrl_IsNull()
    {
        Assert.IsNull(new ListenUrl("http", "localhost", 80).VmSocket);
    }

    [TestMethod]
    public void VmSocket_Set_KeepsHostAndPortAndTakesPartInEquality()
    {
        var address = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5000);

        var listenUrl = new ListenUrl("http", "localhost", 80) { VmSocket = address };

        Assert.AreSame(address, listenUrl.VmSocket);
        Assert.AreEqual("localhost", listenUrl.Host);
        Assert.IsNull(listenUrl.BoundPort);
        Assert.AreNotEqual(new ListenUrl("http", "localhost", 80), listenUrl);
    }

    [TestMethod]
    public void BoundPort_NewListenUrl_IsNull()
    {
        var listenUrl = new ListenUrl("http", "localhost", 0);

        var boundPort = listenUrl.BoundPort;

        Assert.IsNull(boundPort);
    }

    [TestMethod]
    public void WithBoundPort_EphemeralPort_SetsBoundPortAndKeepsTheRest()
    {
        var listenUrl = new ListenUrl("http", "localhost", 0);

        var bound = listenUrl.WithBoundPort(49152);

        Assert.AreEqual(49152, bound.BoundPort);
        Assert.AreEqual("http", bound.Scheme);
        Assert.AreEqual("localhost", bound.Host);
        Assert.AreEqual(0, bound.Port);
        Assert.IsNull(listenUrl.BoundPort);
    }

    [TestMethod]
    public void Equals_BeforeAndAfterBinding_AreNotEqual()
    {
        var listenUrl = new ListenUrl("http", "127.0.0.1", 8080);

        var bound = listenUrl.WithBoundPort(8080);

        Assert.AreNotEqual(listenUrl, bound);
        Assert.AreEqual(bound, listenUrl.WithBoundPort(8080));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(65535)]
    public void WithBoundPort_PortAtTheEdgeOfTheRange_IsAccepted(int boundPort)
    {
        var listenUrl = new ListenUrl("http", "127.0.0.1", 0);

        var bound = listenUrl.WithBoundPort(boundPort);

        Assert.AreEqual(boundPort, bound.BoundPort);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(65536)]
    public void WithBoundPort_PortOutsideTheRange_Throws(int boundPort)
    {
        var listenUrl = new ListenUrl("http", "127.0.0.1", 0);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => listenUrl.WithBoundPort(boundPort));
    }

    [TestMethod]
    [DataRow("https", true)]
    [DataRow("wss", true)]
    [DataRow("ftps", true)]
    [DataRow("imaps", true)]
    [DataRow("pop3s", true)]
    [DataRow("smtps", true)]
    [DataRow("ldaps", true)]
    [DataRow("gophers", true)]
    [DataRow("mqtts", true)]
    [DataRow("smbs", true)]
    [DataRow("s3", true)]
    [DataRow("oci", true)]
    [DataRow("mcps", true)]
    [DataRow("az", true)]
    [DataRow("amqps", true)]
    [DataRow("mqtt5s", true)]
    [DataRow("gs", true)]
    [DataRow("abfss", true)]
    [DataRow("abfs", false)]
    [DataRow("amqp1s", true)]
    [DataRow("amqp1", false)]
    [DataRow("http", false)]
    [DataRow("ftp", false)]
    public void IsImplicitTls_Unset_IsWhatTlsSchemesSaysOfTheScheme(string scheme, bool expected)
    {
        var listenUrl = new ListenUrl(scheme, "127.0.0.1", 0);

        Assert.AreEqual(expected, listenUrl.IsImplicitTls);
        Assert.AreEqual(TlsSchemes.IsImplicitTls(scheme), listenUrl.IsImplicitTls);
    }

    [TestMethod]
    public void IsImplicitTls_SetToFalseForS3_IsPlaintextOnThatListenUrlOnly()
    {
        var plain = new ListenUrl("s3", "127.0.0.1", 9000) { IsImplicitTls = false };
        var secure = new ListenUrl("s3", "127.0.0.1", 9443);

        Assert.IsFalse(plain.IsImplicitTls);
        Assert.IsFalse(plain.WithBoundPort(9000).IsImplicitTls);
        Assert.IsTrue(secure.IsImplicitTls);
        Assert.AreNotEqual(new ListenUrl("s3", "127.0.0.1", 9000), plain);
    }

    [TestMethod]
    public void OnlyTransport_Unset_IsNullSoEveryListenerOfTheSchemeBinds()
    {
        var listenUrl = new ListenUrl("dns", "127.0.0.1", 53);

        Assert.IsNull(listenUrl.OnlyTransport);
    }

    [TestMethod]
    public void OnlyTransport_Set_IsPartOfEqualityAndSurvivesTheBoundPort()
    {
        var datagrams = new ListenUrl("dns", "127.0.0.1", 0) { OnlyTransport = ListenTransport.Datagrams };
        var connections = new ListenUrl("dns", "127.0.0.1", 0) { OnlyTransport = ListenTransport.Connections };

        Assert.AreEqual(ListenTransport.Datagrams, datagrams.WithBoundPort(5300).OnlyTransport);
        Assert.AreEqual(new ListenUrl("dns", "127.0.0.1", 0) { OnlyTransport = ListenTransport.Datagrams }, datagrams);
        Assert.AreNotEqual(connections, datagrams);
        Assert.AreNotEqual(new ListenUrl("dns", "127.0.0.1", 0), datagrams);
    }

    [TestMethod]
    public void IsImplicitTls_SetToTrueForAPlainScheme_IsTls()
    {
        var listenUrl = new ListenUrl("http", "127.0.0.1", 0) { IsImplicitTls = true };

        Assert.IsTrue(listenUrl.IsImplicitTls);
    }

    [TestMethod]
    public void IsDnsOverHttps_NewListenUrl_IsFalseAndTakesPartInEquality()
    {
        var plain = new ListenUrl("dns", "127.0.0.1", 443);
        var overHttps = plain with { IsDnsOverHttps = true };

        Assert.IsFalse(plain.IsDnsOverHttps);
        Assert.IsTrue(overHttps.IsDnsOverHttps);
        Assert.AreNotEqual(plain, overHttps);
    }

    [TestMethod]
    public void OffersHttp2_NewListenUrl_IsFalseAndTakesPartInEquality()
    {
        var plain = new ListenUrl("wss", "127.0.0.1", 443);
        var offering = plain with { OffersHttp2 = true };

        Assert.IsFalse(plain.OffersHttp2);
        Assert.IsTrue(offering.OffersHttp2);
        Assert.AreNotEqual(plain, offering);
    }
}
