namespace Surl.Tls13;

/// <summary>Rebuilding ClientHelloInner from EncodedClientHelloInner, RFC 9849 sections 5.1 and 7.1.</summary>
[TestClass]
public sealed class EncodedClientHelloInnerTests
{
    private const ushort SupportedGroups = 0x000A;
    private const ushort SupportedVersions = 0x002B;
    private const ushort Alpn = 0x0010;
    private const ushort Ech = 0xFE0D;
    private const ushort OuterExtensions = 0xFD00;

    private static readonly byte[] SessionId = [.. Enumerable.Repeat((byte)0x5A, 32)];
    private static readonly (ushort, byte[]) InnerEch = (Ech, [1]);
    private static readonly (ushort, byte[]) Tls13Only = (SupportedVersions, [2, 3, 4]);

    private static readonly ClientHello Outer = ClientHello.Read(new UnitTestClientHelloBytes
    {
        SessionIdVector = [32, .. SessionId],
        Extensions = [(SupportedGroups, [0, 2, 0, 29]), (Alpn, [0, 3, 2, 0x68, 0x32]), Tls13Only, (Ech, [0])],
    }.Write());

    [TestMethod]
    public void Rebuild_WithoutOuterExtensions_TakesTheOuterSessionIdAndDropsThePadding()
    {
        var encoded = Encode(padding: 13, Tls13Only, InnerEch);

        var (hello, message) = EncodedClientHelloInner.Rebuild(encoded, Outer);

        CollectionAssert.AreEqual(SessionId, hello.LegacySessionId);
        CollectionAssert.AreEqual(
            new UnitTestClientHelloBytes { SessionIdVector = [32, .. SessionId], Extensions = [Tls13Only, InnerEch] }.Write(),
            message);
    }

    [TestMethod]
    public void Rebuild_WithOuterExtensions_PutsTheOuterOnesInTheirPlace()
    {
        var encoded = Encode(padding: 0, InnerEch, OuterList(SupportedGroups, SupportedVersions), (0x002D, [1, 1]));

        var (hello, message) = EncodedClientHelloInner.Rebuild(encoded, Outer);

        CollectionAssert.AreEqual(
            new UnitTestClientHelloBytes
            {
                SessionIdVector = [32, .. SessionId],
                Extensions = [InnerEch, (SupportedGroups, [0, 2, 0, 29]), Tls13Only, (0x002D, [1, 1])],
            }.Write(),
            message);
        CollectionAssert.AreEqual(new[] { TlsNamedGroup.X25519 }, hello.SupportedGroups!.ToArray());
    }

    [TestMethod]
    public void Rebuild_AgainstTheRecordedCurlOuter_ExpandsTheExtensionsItNames()
    {
        var outer = ClientHello.Read(UnitTestFixtures.Read("static-8.21.0-win-ech-hard.bin").AsSpan(5));
        ushort[] named = [0x000A, 0x0016, 0x0017, 0x0031, 0x000D, 0x002B, 0x002D, 0x0033];

        var (hello, _) = EncodedClientHelloInner.Rebuild(Encode(padding: 1, InnerEch, OuterList(named)), outer);

        CollectionAssert.AreEqual(
            new ushort[] { Ech, 0x000A, 0x0016, 0x0017, 0x0031, 0x000D, 0x002B, 0x002D, 0x0033 },
            hello.Extensions.Select(extension => (ushort)extension.Type).ToArray());
        CollectionAssert.AreEqual(outer.LegacySessionId, hello.LegacySessionId);
    }

    [TestMethod]
    public void Rebuild_NonZeroPadding_IsIllegalParameter()
    {
        var encoded = Encode(padding: 4, Tls13Only, InnerEch);
        encoded[^2] = 1;

        AssertAlert(TlsAlert.IllegalParameter, encoded);
    }

    [TestMethod]
    [DataRow(new ushort[] { 0x0033 }, DisplayName = "missing from the outer hello")]
    [DataRow(new ushort[] { SupportedGroups, SupportedGroups }, DisplayName = "referenced twice")]
    [DataRow(new ushort[] { Ech }, DisplayName = "encrypted_client_hello referenced")]
    [DataRow(new ushort[] { SupportedVersions, SupportedGroups }, DisplayName = "out of order")]
    [DataRow(new ushort[] { OuterExtensions }, DisplayName = "ech_outer_extensions referenced")]
    public void Rebuild_BadOuterExtensions_IsIllegalParameter(ushort[] named)
    {
        AssertAlert(TlsAlert.IllegalParameter, Encode(padding: 0, Tls13Only, InnerEch, OuterList(named)));
    }

    [TestMethod]
    [DataRow("", DisplayName = "no list")]
    [DataRow("00", DisplayName = "empty list")]
    [DataRow("01AA", DisplayName = "odd list")]
    [DataRow("04000A", DisplayName = "list overruns")]
    [DataRow("02000A00", DisplayName = "bytes after the list")]
    public void Rebuild_BadOuterExtensionsLength_IsDecodeError(string data)
    {
        AssertAlert(TlsAlert.DecodeError, Encode(padding: 0, Tls13Only, InnerEch, (OuterExtensions, Convert.FromHexString(data))));
    }

    [TestMethod]
    public void Rebuild_OuterExtensionAlreadyInTheInnerHello_IsIllegalParameter()
    {
        AssertAlert(TlsAlert.IllegalParameter, Encode(padding: 0, Tls13Only, InnerEch, OuterList(SupportedVersions)));
    }

    [TestMethod]
    public void Rebuild_ExtensionsTooLongOnceExpanded_IsIllegalParameter()
    {
        var outer = ClientHello.Read(new UnitTestClientHelloBytes { Extensions = [(0x0015, new byte[40000])] }.Write());

        var encoded = Encode(padding: 0, Tls13Only, InnerEch, (0x1234, new byte[30000]), OuterList(0x0015));

        var alert = Assert.ThrowsExactly<TlsAlertException>(() => EncodedClientHelloInner.Rebuild(encoded, outer));
        Assert.AreEqual(TlsAlert.IllegalParameter, alert.Alert);
    }

    [TestMethod]
    [DataRow("", DisplayName = "no inner extension")]
    [DataRow("00", DisplayName = "outer type")]
    [DataRow("0100", DisplayName = "not well formed")]
    public void Rebuild_WithoutAWellFormedInnerExtension_IsIllegalParameter(string data)
    {
        var encoded = data.Length == 0
            ? Encode(padding: 0, Tls13Only)
            : Encode(padding: 0, Tls13Only, (Ech, Convert.FromHexString(data)));

        AssertAlert(TlsAlert.IllegalParameter, encoded);
    }

    [TestMethod]
    [DataRow("", DisplayName = "no supported_versions")]
    [DataRow("0403040303", DisplayName = "TLS 1.2 beside 1.3")]
    public void Rebuild_OfferingTls12OrBelow_IsIllegalParameter(string versions)
    {
        var encoded = versions.Length == 0
            ? Encode(padding: 0, InnerEch)
            : Encode(padding: 0, InnerEch, (SupportedVersions, Convert.FromHexString(versions)));

        AssertAlert(TlsAlert.IllegalParameter, encoded);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(34)]
    [DataRow(35)]
    [DataRow(39)]
    [DataRow(41)]
    public void Rebuild_Truncated_IsDecodeError(int length)
    {
        AssertAlert(TlsAlert.DecodeError, Encode(padding: 0, Tls13Only, InnerEch)[..length]);
    }

    private static void AssertAlert(TlsAlert expected, byte[] encoded)
    {
        var alert = Assert.ThrowsExactly<TlsAlertException>(() => EncodedClientHelloInner.Rebuild(encoded, Outer));

        Assert.AreEqual(expected, alert.Alert);
    }

    private static (ushort, byte[]) OuterList(params ushort[] types) =>
        (OuterExtensions, [(byte)(types.Length * 2), .. types.SelectMany(type => new[] { (byte)(type >> 8), (byte)type })]);

    /// <summary>A ClientHello body with an empty session ID, then <paramref name="padding"/> zeros.</summary>
    private static byte[] Encode(int padding, params (ushort, byte[])[] extensions) =>
        [.. new UnitTestClientHelloBytes { Extensions = extensions }.Write()[4..], .. new byte[padding]];
}
