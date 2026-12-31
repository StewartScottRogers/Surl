using System.Xml.Linq;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// Guards the rule that keeps the protocol servers independent (ADR-0002): a protocol server
/// references Abstractions and the horizontal libraries ADR-0002 lists, never another
/// protocol server, and each horizontal library references only what its row allows. The
/// project files are read from the repository, so a new reference fails here the moment it
/// is added. The extended servers, <c>Surl.Extended.Protocol.*</c>, are protocol servers under
/// the same rule (ADR-0083), and no original server may reference one.
/// </summary>
[TestClass]
public sealed class ProtocolIsolationTests
{
    private const string Abstractions = "Surl.Protocol.Abstractions.UnitLibrary";
    private const string Compression = "Surl.Compression.UnitLibrary";
    private const string Content = "Surl.Content.UnitLibrary";
    private const string Cookies = "Surl.Cookies.UnitLibrary";
    private const string Cryptography = "Surl.Cryptography.UnitLibrary";
    private const string BcryptPbkdf = "Surl.Cryptography.BcryptPbkdf.UnitLibrary";
    private const string Blake2s = "Surl.Cryptography.Blake2s.UnitLibrary";
    private const string BlindRsa = "Surl.Cryptography.BlindRsa.UnitLibrary";
    private const string Blowfish = "Surl.Cryptography.Blowfish.UnitLibrary";
    private const string Cast128 = "Surl.Cryptography.Cast128.UnitLibrary";
    private const string ChaCha20 = "Surl.Cryptography.ChaCha20.UnitLibrary";
    private const string Curve25519 = "Surl.Cryptography.Curve25519.UnitLibrary";
    private const string Curve448 = "Surl.Cryptography.Curve448.UnitLibrary";
    private const string Dsa = "Surl.Cryptography.Dsa.UnitLibrary";
    private const string Ed25519 = "Surl.Cryptography.Ed25519.UnitLibrary";
    private const string Hpke = "Surl.Cryptography.Hpke.UnitLibrary";
    private const string Noise = "Surl.Cryptography.Noise.UnitLibrary";
    private const string Poly1305 = "Surl.Cryptography.Poly1305.UnitLibrary";
    private const string Rc4 = "Surl.Cryptography.Rc4.UnitLibrary";
    private const string Ripemd160 = "Surl.Cryptography.Ripemd160.UnitLibrary";
    private const string Sm2 = "Surl.Cryptography.Sm2.UnitLibrary";
    private const string Srp = "Surl.Cryptography.Srp.UnitLibrary";
    private const string Voprf = "Surl.Cryptography.Voprf.UnitLibrary";
    private const string Dpop = "Surl.Dpop.UnitLibrary";
    private const string Dtls = "Surl.Dtls.UnitLibrary";
    private const string Hpack = "Surl.Hpack.UnitLibrary";
    private const string Http2 = "Surl.Http2.UnitLibrary";
    private const string Http3 = "Surl.Http3.UnitLibrary";
    private const string HttpMessage = "Surl.HttpMessage.UnitLibrary";
    private const string HttpProxy = "Surl.Protocol.HttpProxy.UnitLibrary";
    private const string HttpServing = "Surl.HttpServing.UnitLibrary";
    private const string Jose = "Surl.Jose.UnitLibrary";
    private const string Kerberos = "Surl.Kerberos.UnitLibrary";
    private const string LineProtocol = "Surl.LineProtocol.UnitLibrary";
    private const string MailStore = "Surl.MailStore.UnitLibrary";
    private const string McpServing = "Surl.McpServing.UnitLibrary";
    private const string MessageBus = "Surl.MessageBus.UnitLibrary";
    private const string MlKem = "Surl.Cryptography.MlKem.UnitLibrary";
    private const string ObliviousHttp = "Surl.ObliviousHttp.UnitLibrary";
    private const string OpenIdProvider = "Surl.OpenIdProvider.UnitLibrary";
    private const string Otlp = "Surl.Otlp.UnitLibrary";
    private const string PrivacyPass = "Surl.PrivacyPass.UnitLibrary";
    private const string Qpack = "Surl.Qpack.UnitLibrary";
    private const string Quic = "Surl.Quic.UnitLibrary";
    private const string Socks = "Surl.Protocol.Socks.UnitLibrary";
    private const string Tls13 = "Surl.Tls13.UnitLibrary";
    private const string TlsSrp = "Surl.TlsSrp.UnitLibrary";
    private const string TunnelIp = "Surl.TunnelIp.UnitLibrary";
    private const string WebSocket = "Surl.WebSocket.UnitLibrary";
    private const string WebDav = "Surl.WebDav.UnitLibrary";
    private const string WebSocketGraphqlTransportWs = "Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary";
    private const string WebSocketWamp = "Surl.WebSocketSubprotocol.Wamp.UnitLibrary";
    private const string WebSocketStomp = "Surl.WebSocketSubprotocol.Stomp.UnitLibrary";
    private const string ExtendedRedis = "Surl.Extended.Protocol.Redis.UnitLibrary";
    private const string ExtendedDnsQuery = "Surl.Extended.Protocol.DnsQuery.UnitLibrary";
    private const string ExtendedServerPrefix = "Surl.Extended.Protocol.";
    private const string Composition = "Surl.Composition.UnitLibrary";
    private const string CompositionStores = "Surl.Composition.Stores.UnitLibrary";

    /// <summary>
    /// The composition roots (ADR-0099, decision 11): the hosts and the composition they share,
    /// which reference every protocol server and so may be referenced by none of them.
    /// </summary>
    private static readonly string[] CompositionRoots = ["Surl.Console", Composition, CompositionStores, "Surl.Api", "Surl.Mcp"];

    /// <summary>
    /// ADR-0002's table, with the rows and row references ADR-0048, ADR-0050, ADR-0051,
    /// ADR-0057, ADR-0061, ADR-0070, ADR-0081, ADR-0082, ADR-0084, ADR-0086, ADR-0087,
    /// ADR-0100, ADR-0103, ADR-0105, ADR-0122, ADR-0147, ADR-0157, ADR-0189 and ADR-0235 add: each
    /// horizontal library a protocol server may reference, with the projects that library may
    /// itself reference.
    /// </summary>
    private static readonly Dictionary<string, string[]> HorizontalLibraries = new()
    {
        [Compression] = [],
        [Content] = [Abstractions],
        [Cookies] = [Abstractions],
        [Cryptography] = [],
        [BcryptPbkdf] = [Blowfish],
        [Blake2s] = [],
        [BlindRsa] = [],
        [Blowfish] = [],
        [Cast128] = [],
        [ChaCha20] = [],
        [Curve25519] = [],
        [Curve448] = [],
        [Dsa] = [],
        [Ed25519] = [Curve25519],
        [Hpke] = [ChaCha20, Curve25519, Curve448, Poly1305],
        [MlKem] = [],
        [Noise] = [Blake2s, ChaCha20, Curve25519, Poly1305],
        [Poly1305] = [],
        [Rc4] = [],
        [Ripemd160] = [],
        [Sm2] = [],
        [Srp] = [],
        [Voprf] = [],
        [Dpop] = [Jose],
        [Dtls] = [Abstractions, Curve25519],
        [Hpack] = [],
        [Http2] = [Abstractions, Hpack],
        [Http3] = [Abstractions, Quic, Qpack],
        [HttpMessage] = [Abstractions],
        [HttpServing] = [Abstractions, HttpMessage, Content],
        [Jose] = [],
        [Kerberos] = [],
        [LineProtocol] = [Abstractions],
        [MailStore] = [Abstractions, Content],
        [McpServing] = [],
        [MessageBus] = [Abstractions, Content],
        [ObliviousHttp] = [Hpke],
        [OpenIdProvider] = [Abstractions, Dpop, HttpMessage, HttpServing, Jose],
        [Otlp] = [Abstractions],
        [PrivacyPass] = [BlindRsa, Voprf],
        [Qpack] = [Hpack],
        [Quic] = [Abstractions, Tls13, ChaCha20, Poly1305],
        [Tls13] = [ChaCha20, Curve25519, Curve448, Hpke, MlKem, Poly1305, Sm2],
        [TlsSrp] = [Dsa, Srp],
        [TunnelIp] = [Abstractions],
        [WebDav] = [Abstractions, Content],
        [WebSocket] = [Abstractions, HttpMessage],
        [WebSocketGraphqlTransportWs] = [Abstractions, MessageBus, WebSocket],
        [WebSocketWamp] = [Abstractions, MessageBus, WebSocket],
        [WebSocketStomp] = [Abstractions, MessageBus, WebSocket],
    };

    [TestMethod]
    public void ScannedFiles_BuildOutputAndAFolderHoldingItsOwnGitFile_AreSkipped()
    {
        var temporaryRoot = Path.Combine(Path.GetTempPath(), "surl-isolation-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(temporaryRoot, "Protocols", "Surl.Outside.csproj");
        var nested = Path.Combine(temporaryRoot, ".claude", "worktrees", "agent-1");
        var inside = Path.Combine(nested, "Protocols", "Surl.Inside.csproj");
        var built = Path.Combine(temporaryRoot, "Protocols", "obj", "Surl.Built.csproj");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
            Directory.CreateDirectory(Path.GetDirectoryName(inside)!);
            File.WriteAllText(outside, "<Project />");
            File.WriteAllText(inside, "<Project />");
            Directory.CreateDirectory(Path.GetDirectoryName(built)!);
            File.WriteAllText(built, "<Project />");
            File.WriteAllText(Path.Combine(nested, ".git"), "gitdir: elsewhere");

            var found = ScannedFiles(temporaryRoot, temporaryRoot, "*.csproj").ToList();

            Assert.HasCount(1, found);
            Assert.AreEqual(outside, found[0]);
        }
        finally
        {
            Directory.Delete(temporaryRoot, recursive: true);
        }
    }

    [TestMethod]
    public void EveryProtocolServer_ReferencesOnlyAbstractionsAndHorizontalLibraries()
    {
        var violations = new List<string>();

        foreach (var project in ProtocolServers())
        {
            foreach (var referenced in ForbiddenProtocolReferences(ProjectReferences(project)))
            {
                violations.Add($"{ProjectName(project)} -> {referenced}");
            }
        }

        Assert.IsEmpty(
            violations,
            "A protocol server may reference only Abstractions and ADR-0002's horizontal libraries: "
                + string.Join(", ", violations));
    }

    [TestMethod]
    public void EveryOriginalProtocolServer_ReferencesNoExtendedServer()
    {
        var violations = new List<string>();

        foreach (var project in ProtocolServers().Where(path => !IsExtendedServer(ProjectName(path))))
        {
            foreach (var referenced in ExtendedServerReferences(ProjectReferences(project)))
            {
                violations.Add($"{ProjectName(project)} -> {referenced}");
            }
        }

        Assert.IsEmpty(
            violations,
            "An original protocol server may not reference an extended server (ADR-0083): "
                + string.Join(", ", violations));
    }

    [TestMethod]
    [DataRow(ExtendedRedis, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(ExtendedRedis, "Surl.Extended.Protocol.Mqtt5.UnitLibrary")]
    [DataRow("Surl.Protocol.Http.UnitLibrary", ExtendedRedis)]
    [DataRow(HttpProxy, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow("Surl.Protocol.Http.UnitLibrary", HttpProxy)]
    [DataRow(Socks, HttpProxy)]
    [DataRow(HttpProxy, Socks)]
    public void ForbiddenProtocolReferences_ServerReferencingAnotherServer_IsForbidden(
        string server, string referenced)
    {
        var forbidden = ForbiddenProtocolReferences([Abstractions, referenced]);

        Assert.HasCount(1, forbidden, $"{server} -> {referenced} should be forbidden.");
        Assert.AreEqual(referenced, forbidden[0]);
    }

    /// <summary>
    /// The HTTP proxy server (ADR-0088 decision 1) is found as a protocol server, so the rules
    /// above hold it: it references only Abstractions and horizontal libraries, and has its
    /// test project beside it.
    /// </summary>
    [TestMethod]
    public void ProtocolServers_IncludeTheHttpProxy()
    {
        var proxy = ProtocolServers().Single(path => ProjectName(path) == HttpProxy);

        Assert.IsEmpty(ForbiddenProtocolReferences(ProjectReferences(proxy)));
    }

    /// <summary>
    /// The SOCKS server (ADR-0121 decision 1) is found as a protocol server, so the rules above
    /// hold it: it references only Abstractions and horizontal libraries, never another
    /// protocol server.
    /// </summary>
    [TestMethod]
    public void ProtocolServers_IncludeTheSocksServer()
    {
        var socks = ProtocolServers().Single(path => ProjectName(path) == Socks);

        Assert.IsEmpty(ForbiddenProtocolReferences(ProjectReferences(socks)));
    }

    /// <summary>
    /// The extended DNS server (ADR-0222, amending ADR-0002 decision 3) references the HPKE library for Oblivious DoH, and
    /// that is within the horizontal libraries a protocol server may reference.
    /// </summary>
    [TestMethod]
    public void ProtocolServers_IncludeTheExtendedDnsServerReferencingHpke()
    {
        var dns = ProtocolServers().Single(path => ProjectName(path) == ExtendedDnsQuery);
        var references = ProjectReferences(dns);

        CollectionAssert.Contains(references.ToList(), Hpke);
        Assert.IsEmpty(ForbiddenProtocolReferences(references));
    }

    /// <summary>
    /// The WebSocket server's HTTP/2 reference (ADR-0227 decision 1, BL-2780) is allowed: it names <c>Surl.Http2</c>
    /// directly and no protocol server.
    /// </summary>
    [TestMethod]
    public void ProtocolServers_IncludeTheWebSocketServer_ReferencingHttp2ForExtendedConnect()
    {
        var ws = ProtocolServers().Single(path => ProjectName(path) == "Surl.Protocol.Ws.UnitLibrary");

        var references = ProjectReferences(ws);

        CollectionAssert.Contains(references.ToList(), Http2);
        Assert.IsEmpty(ForbiddenProtocolReferences(references));
    }

    /// <summary>
    /// The WebSocket server's HTTP/3 reference (ADR-0227 decision 1, BL-2781) is allowed: it names <c>Surl.Http3</c>
    /// directly and no protocol server.
    /// </summary>
    [TestMethod]
    public void ProtocolServers_IncludeTheWebSocketServer_ReferencingHttp3ForExtendedConnect()
    {
        var ws = ProtocolServers().Single(path => ProjectName(path) == "Surl.Protocol.Ws.UnitLibrary");

        var references = ProjectReferences(ws);

        CollectionAssert.Contains(references.ToList(), Http3);
        Assert.IsEmpty(ForbiddenProtocolReferences(references));
    }

    /// <summary>
    /// The MASQUE server (ADR-0216 decision 1) is found as a protocol server and references the abstractions,
    /// <c>Surl.Http3</c>, <c>Surl.HttpMessage</c> (the HTTP/1.1 Upgrade of BL-2914), <c>Surl.Quic</c> and <c>Surl.TunnelIp</c> (the last for CONNECT-IP) and nothing else.
    /// </summary>
    [TestMethod]
    public void ProtocolServers_IncludeTheMasqueServer_ReferencingOnlyAbstractionsHttp3HttpMessageQuicAndTunnelIp()
    {
        var masque = ProtocolServers().Single(path => ProjectName(path) == "Surl.Extended.Protocol.Masque.UnitLibrary");

        Assert.IsEmpty(ProjectReferences(masque).Except([Abstractions, Http3, HttpMessage, Quic, TunnelIp]));
        Assert.IsEmpty(ForbiddenProtocolReferences(ProjectReferences(masque)));
    }

    [TestMethod]
    [DataRow(ExtendedRedis, true)]
    [DataRow("Surl.Protocol.Http.UnitLibrary", false)]
    [DataRow(Abstractions, false)]
    [DataRow(HttpMessage, false)]
    public void IsExtendedServer_ProjectName_SaysWhetherItIsAnExtendedServer(string projectName, bool expected)
    {
        Assert.AreEqual(expected, IsExtendedServer(projectName));
    }

    [TestMethod]
    public void ExtendedServerReferences_OriginalServerReferencingAnExtendedServer_ReturnsIt()
    {
        var found = ExtendedServerReferences([Abstractions, HttpMessage, ExtendedRedis]);

        Assert.HasCount(1, found);
        Assert.AreEqual(ExtendedRedis, found[0]);
    }

    [TestMethod]
    public void EveryHorizontalLibrary_ReferencesOnlyItsRow()
    {
        var root = RepositoryRoot();
        var violations = new List<string>();

        foreach (var library in HorizontalLibraries.Keys)
        {
            var project = ProjectFile(root, library);

            foreach (var referenced in ForbiddenHorizontalReferences(library, ProjectReferences(project)))
            {
                violations.Add($"{library} -> {referenced}");
            }
        }

        Assert.IsEmpty(
            violations,
            "A horizontal library may reference only its row of ADR-0002: " + string.Join(", ", violations));
    }

    [TestMethod]
    [DataRow(Abstractions)]
    [DataRow(Compression)]
    [DataRow(Content)]
    [DataRow(Cookies)]
    [DataRow(Cryptography)]
    [DataRow(BcryptPbkdf)]
    [DataRow(Blake2s)]
    [DataRow(BlindRsa)]
    [DataRow(Blowfish)]
    [DataRow(Cast128)]
    [DataRow(ChaCha20)]
    [DataRow(Curve25519)]
    [DataRow(Curve448)]
    [DataRow(Dsa)]
    [DataRow(Ed25519)]
    [DataRow(Hpke)]
    [DataRow(MlKem)]
    [DataRow(Noise)]
    [DataRow(Poly1305)]
    [DataRow(Rc4)]
    [DataRow(Ripemd160)]
    [DataRow(Sm2)]
    [DataRow(Srp)]
    [DataRow(Voprf)]
    [DataRow(Dpop)]
    [DataRow(Dtls)]
    [DataRow(Hpack)]
    [DataRow(Http2)]
    [DataRow(Http3)]
    [DataRow(HttpMessage)]
    [DataRow(HttpServing)]
    [DataRow(Jose)]
    [DataRow(Kerberos)]
    [DataRow(LineProtocol)]
    [DataRow(MailStore)]
    [DataRow(McpServing)]
    [DataRow(MessageBus)]
    [DataRow(ObliviousHttp)]
    [DataRow(OpenIdProvider)]
    [DataRow(PrivacyPass)]
    [DataRow(Qpack)]
    [DataRow(Quic)]
    [DataRow(Tls13)]
    [DataRow(TlsSrp)]
    [DataRow(TunnelIp)]
    [DataRow(WebDav)]
    [DataRow(WebSocket)]
    [DataRow(WebSocketGraphqlTransportWs)]
    [DataRow(WebSocketWamp)]
    [DataRow(WebSocketStomp)]
    public void ForbiddenProtocolReferences_AllowedLibrary_IsNotForbidden(string referenced)
    {
        Assert.IsEmpty(ForbiddenProtocolReferences([referenced]));
    }

    [TestMethod]
    [DataRow("Surl.Protocol.Http.UnitLibrary")]
    [DataRow("Surl.Protocol.Ftp.UnitLibrary")]
    [DataRow("Surl.Networking.UnitLibrary")]
    [DataRow("Surl.Core.UnitLibrary")]
    [DataRow("Surl.Console")]
    [DataRow("Surl.Composition.UnitLibrary")]
    [DataRow("Surl.Api")]
    [DataRow("Surl.Authentication.UnitLibrary")]
    [DataRow("Surl.Cli.UnitLibrary")]
    public void ForbiddenProtocolReferences_OtherProject_IsForbidden(string referenced)
    {
        var forbidden = ForbiddenProtocolReferences([Abstractions, referenced]);

        Assert.HasCount(1, forbidden);
        Assert.AreEqual(referenced, forbidden[0]);
    }

    [TestMethod]
    [DataRow(Content, Abstractions)]
    [DataRow(BcryptPbkdf, Blowfish)]
    [DataRow(Dpop, Jose)]
    [DataRow(Ed25519, Curve25519)]
    [DataRow(HttpMessage, Abstractions)]
    [DataRow(Dtls, Abstractions)]
    [DataRow(Dtls, Curve25519)]
    [DataRow(Http2, Abstractions)]
    [DataRow(Hpke, ChaCha20)]
    [DataRow(Hpke, Curve25519)]
    [DataRow(Hpke, Curve448)]
    [DataRow(Hpke, Poly1305)]
    [DataRow(Noise, Blake2s)]
    [DataRow(Noise, ChaCha20)]
    [DataRow(Noise, Curve25519)]
    [DataRow(Noise, Poly1305)]
    [DataRow(Http2, Hpack)]
    [DataRow(Http3, Abstractions)]
    [DataRow(Http3, Quic)]
    [DataRow(Http3, Qpack)]
    [DataRow(HttpServing, Content)]
    [DataRow(HttpServing, HttpMessage)]
    [DataRow(LineProtocol, Abstractions)]
    [DataRow(MailStore, Abstractions)]
    [DataRow(MailStore, Content)]
    [DataRow(OpenIdProvider, Abstractions)]
    [DataRow(OpenIdProvider, Dpop)]
    [DataRow(OpenIdProvider, HttpMessage)]
    [DataRow(OpenIdProvider, HttpServing)]
    [DataRow(OpenIdProvider, Jose)]
    [DataRow(Otlp, Abstractions)]
    [DataRow(PrivacyPass, BlindRsa)]
    [DataRow(PrivacyPass, Voprf)]
    [DataRow(TunnelIp, Abstractions)]
    [DataRow(WebDav, Abstractions)]
    [DataRow(WebDav, Content)]
    [DataRow(WebSocketGraphqlTransportWs, Abstractions)]
    [DataRow(WebSocketGraphqlTransportWs, MessageBus)]
    [DataRow(WebSocketGraphqlTransportWs, WebSocket)]
    [DataRow(WebSocketWamp, Abstractions)]
    [DataRow(WebSocketWamp, MessageBus)]
    [DataRow(WebSocketWamp, WebSocket)]
    [DataRow(WebSocketStomp, Abstractions)]
    [DataRow(WebSocketStomp, MessageBus)]
    [DataRow(WebSocketStomp, WebSocket)]
    [DataRow(Qpack, Hpack)]
    [DataRow(Quic, Abstractions)]
    [DataRow(Quic, Tls13)]
    [DataRow(Quic, ChaCha20)]
    [DataRow(Quic, Poly1305)]
    [DataRow(Tls13, ChaCha20)]
    [DataRow(Tls13, Curve25519)]
    [DataRow(Tls13, Curve448)]
    [DataRow(Tls13, Hpke)]
    [DataRow(Tls13, MlKem)]
    [DataRow(Tls13, Poly1305)]
    [DataRow(Tls13, Sm2)]
    [DataRow(TlsSrp, Dsa)]
    [DataRow(TlsSrp, Srp)]
    public void ForbiddenHorizontalReferences_ReferenceInItsRow_IsNotForbidden(
        string library, string referenced)
    {
        Assert.IsEmpty(ForbiddenHorizontalReferences(library, [referenced]));
    }

    [TestMethod]
    [DataRow(Cryptography, Abstractions)]
    [DataRow(Content, Cryptography)]
    [DataRow(Content, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(Content, "Surl.Networking.UnitLibrary")]
    [DataRow(Cryptography, "Surl.Core.UnitLibrary")]
    [DataRow(Curve25519, Ed25519)]
    [DataRow(MlKem, Curve25519)]
    [DataRow(Curve448, Curve25519)]
    [DataRow(Sm2, Cryptography)]
    [DataRow(ChaCha20, Poly1305)]
    [DataRow(Poly1305, ChaCha20)]
    [DataRow(Blowfish, BcryptPbkdf)]
    [DataRow(Blake2s, Blowfish)]
    [DataRow(Blake2s, Poly1305)]
    [DataRow(BlindRsa, Abstractions)]
    [DataRow(BlindRsa, Cryptography)]
    [DataRow(Voprf, Abstractions)]
    [DataRow(Voprf, Cryptography)]
    [DataRow(Noise, Abstractions)]
    [DataRow(Noise, Hpke)]
    [DataRow(Cast128, Blowfish)]
    [DataRow(Kerberos, Cryptography)]
    [DataRow(Kerberos, Abstractions)]
    [DataRow(Ed25519, Cryptography)]
    [DataRow(Hpack, Abstractions)]
    [DataRow(Hpack, HttpMessage)]
    [DataRow(Dpop, Abstractions)]
    [DataRow(Dpop, HttpMessage)]
    [DataRow(Dpop, Cryptography)]
    [DataRow(Http2, HttpServing)]
    [DataRow(Http2, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(Http3, Http2)]
    [DataRow(Http3, Hpack)]
    [DataRow(Http3, HttpServing)]
    [DataRow(Http3, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(HttpMessage, Content)]
    [DataRow(HttpMessage, LineProtocol)]
    [DataRow(HttpMessage, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(Dtls, Tls13)]
    [DataRow(HttpServing, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(HttpServing, LineProtocol)]
    [DataRow(HttpMessage, "Surl.Networking.UnitLibrary")]
    [DataRow(LineProtocol, Content)]
    [DataRow(LineProtocol, MailStore)]
    [DataRow(MailStore, LineProtocol)]
    [DataRow(MailStore, "Surl.Networking.UnitLibrary")]
    [DataRow(ObliviousHttp, Abstractions)]
    [DataRow(OpenIdProvider, Content)]
    [DataRow(OpenIdProvider, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(Otlp, Content)]
    [DataRow(Otlp, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(Otlp, "Surl.Networking.UnitLibrary")]
    [DataRow(PrivacyPass, Abstractions)]
    [DataRow(PrivacyPass, Content)]
    [DataRow(PrivacyPass, Cryptography)]
    [DataRow(PrivacyPass, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(TunnelIp, Content)]
    [DataRow(TunnelIp, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(TunnelIp, "Surl.Networking.UnitLibrary")]
    [DataRow(WebDav, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(WebDav, "Surl.Networking.UnitLibrary")]
    [DataRow(WebSocketGraphqlTransportWs, Content)]
    [DataRow(WebSocketGraphqlTransportWs, HttpMessage)]
    [DataRow(WebSocketGraphqlTransportWs, "Surl.Protocol.Ws.UnitLibrary")]
    [DataRow(WebSocketWamp, Content)]
    [DataRow(WebSocketWamp, HttpMessage)]
    [DataRow(WebSocketWamp, "Surl.Protocol.Ws.UnitLibrary")]
    [DataRow(WebSocketWamp, WebSocketGraphqlTransportWs)]
    [DataRow(WebSocketStomp, Content)]
    [DataRow(WebSocketStomp, HttpMessage)]
    [DataRow(WebSocketStomp, "Surl.Protocol.Ws.UnitLibrary")]
    [DataRow(WebSocketStomp, WebSocketGraphqlTransportWs)]
    [DataRow(WebSocketStomp, WebSocketWamp)]
    [DataRow(Qpack, Abstractions)]
    [DataRow(Qpack, Quic)]
    [DataRow(Quic, Hpack)]
    [DataRow(Tls13, Abstractions)]
    [DataRow(Tls13, Cryptography)]
    [DataRow(Tls13, "Surl.Protocol.Http.UnitLibrary")]
    [DataRow(TlsSrp, Dtls)]
    [DataRow(TlsSrp, Abstractions)]
    public void ForbiddenHorizontalReferences_ReferenceOutsideItsRow_IsForbidden(
        string library, string referenced)
    {
        var forbidden = ForbiddenHorizontalReferences(library, [referenced]);

        Assert.HasCount(1, forbidden);
        Assert.AreEqual(referenced, forbidden[0]);
    }

    [TestMethod]
    public void EveryProjectOutsideTheHostsAndConformance_ReferencesNoCompositionRoot()
    {
        var root = RepositoryRoot();
        var violations = new List<string>();

        foreach (var project in ProjectsUnder(root, "Foundation", "Cryptography", "Protocols"))
        {
            foreach (var referenced in CompositionRootReferences(ProjectReferences(project)))
            {
                violations.Add($"{ProjectName(project)} -> {referenced}");
            }
        }

        Assert.IsEmpty(
            violations,
            "No protocol server or horizontal library may reference a composition root (ADR-0099, decision 11): "
                + string.Join(", ", violations));
    }

    [TestMethod]
    public void Composition_ReferencesNoHost()
    {
        var project = ProjectFile(RepositoryRoot(), Composition);

        var hosts = CompositionRootReferences(ProjectReferences(project)).Where(root => root != CompositionStores).ToList();

        Assert.IsEmpty(
            hosts,
            $"{Composition} may reference no host (ADR-0099, decision 11): " + string.Join(", ", hosts));
    }

    [TestMethod]
    public void CompositionStores_ReferencesNoHostNoCliAndNoComposition()
    {
        var project = ProjectFile(RepositoryRoot(), CompositionStores);

        var forbidden = ProjectReferences(project)
            .Where(referenced => CompositionRoots.Contains(referenced) || referenced == "Surl.Cli.UnitLibrary")
            .ToList();

        Assert.IsEmpty(
            forbidden,
            $"{CompositionStores} references no host, neither Surl.Cli nor Surl.Composition (ADR-0206, decision 4): "
                + string.Join(", ", forbidden));
    }

    [TestMethod]
    [DataRow("Surl.Console")]
    [DataRow(Composition)]
    [DataRow("Surl.Api")]
    [DataRow("Surl.Mcp")]
    public void CompositionRootReferences_CompositionRoot_IsFound(string referenced)
    {
        var found = CompositionRootReferences([Abstractions, referenced]);

        Assert.HasCount(1, found);
        Assert.AreEqual(referenced, found[0]);
    }

    [TestMethod]
    public void Abstractions_ReferencesNothing()
    {
        var project = ProjectFile(RepositoryRoot(), Abstractions);

        var references = ProjectReferences(project);

        Assert.IsEmpty(
            references,
            $"{Abstractions} must reference nothing: " + string.Join(", ", references));
    }

    [TestMethod]
    public void EveryProtocolServer_HasAMatchingTestProjectBesideIt()
    {
        foreach (var project in ProtocolServers())
        {
            var tests = ProjectName(project).Replace(".UnitLibrary", ".UnitTests");
            var categoryFolder = Path.GetDirectoryName(Path.GetDirectoryName(project))!;

            Assert.IsTrue(
                File.Exists(Path.Combine(categoryFolder, tests, tests + ".csproj")),
                $"{tests} is missing from {categoryFolder}.");
        }
    }

    /// <summary>
    /// Returns the references a protocol server may not have: everything except Abstractions
    /// and the horizontal libraries ADR-0002 lists.
    /// </summary>
    private static List<string> ForbiddenProtocolReferences(IEnumerable<string> references) =>
        references
            .Where(referenced => referenced != Abstractions
                && !HorizontalLibraries.ContainsKey(referenced))
            .ToList();

    /// <summary>
    /// Returns the references the named horizontal library may not have: everything outside
    /// its row of ADR-0002.
    /// </summary>
    private static List<string> ForbiddenHorizontalReferences(
        string library, IEnumerable<string> references) =>
        references
            .Where(referenced => !HorizontalLibraries[library].Contains(referenced))
            .ToList();

    /// <summary>
    /// Returns the references that name an extended server, which no original protocol server
    /// may have (ADR-0083).
    /// </summary>
    private static List<string> ExtendedServerReferences(IEnumerable<string> references) =>
        references.Where(IsExtendedServer).ToList();

    private static bool IsExtendedServer(string projectName) =>
        projectName.StartsWith(ExtendedServerPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Returns the references that name a composition root, which no protocol server, horizontal
    /// library or (for <c>Surl.Composition</c>) composition may have (ADR-0099, decision 11).
    /// </summary>
    private static List<string> CompositionRootReferences(IEnumerable<string> references) =>
        references.Where(referenced => CompositionRoots.Contains(referenced)).ToList();

    /// <summary>
    /// Returns every csproj under the named category folders of the repository, outside build output.
    /// </summary>
    private static IEnumerable<string> ProjectsUnder(string root, params string[] categoryFolders) =>
        categoryFolders
            .Select(folder => Path.Combine(root, folder))
            .SelectMany(folder => ScannedFiles(root, folder, "*.csproj"));

    /// <summary>
    /// Returns every protocol server's csproj: the original servers,
    /// <c>Surl.Protocol.*.UnitLibrary</c> except Abstractions, and the extended servers,
    /// <c>Surl.Extended.Protocol.*.UnitLibrary</c> (ADR-0083).
    /// </summary>
    private static IEnumerable<string> ProtocolServers()
    {
        var root = RepositoryRoot();

        return new[] { "Surl.Protocol.*.UnitLibrary.csproj", ExtendedServerPrefix + "*.UnitLibrary.csproj" }
            .SelectMany(pattern => ScannedFiles(root, root, pattern))
            .Where(path => ProjectName(path) != Abstractions);
    }

    /// <summary>
    /// Returns the path of the named project's csproj, in whichever category folder holds
    /// it (CLAUDE.md, "Repository layout").
    /// </summary>
    private static string ProjectFile(string root, string projectName)
    {
        var matches = ScannedFiles(root, root, projectName + ".csproj").ToList();

        Assert.HasCount(1, matches, $"{projectName}.csproj should exist exactly once.");

        return matches[0];
    }

    /// <summary>
    /// Returns the files matching the pattern below the folder that the one skip rule keeps:
    /// none under build output and none inside a nested git worktree or checkout. A folder the
    /// rule skips is never entered, so the worktrees under <c>.claude</c> cost nothing (BL-3071).
    /// The folder is the root or one below it that the rule does not skip.
    /// </summary>
    internal static IEnumerable<string> ScannedFiles(string root, string folder, string pattern)
    {
        var folders = new Stack<string>([folder]);

        while (folders.TryPop(out var current))
        {
            foreach (var file in Directory.EnumerateFiles(current, pattern))
            {
                yield return file;
            }

            foreach (var child in Directory.EnumerateDirectories(current))
            {
                if (!IsUnderBuildOutput(root, Path.Combine(child, "any-file")))
                {
                    folders.Push(child);
                }
            }
        }
    }

    /// <summary>
    /// The one skip rule: a path is skipped when, below the root, a segment is build output
    /// (<c>bin</c>, <c>obj</c>, <c>.git</c>) or a folder holds a <c>.git</c> file or folder of
    /// its own, which makes it the root of another worktree or checkout.
    /// </summary>
    internal static bool IsUnderBuildOutput(string root, string path)
    {
        var segments = Path.GetRelativePath(root, path)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (segments.Any(segment => segment is "bin" or "obj" or ".git"))
        {
            return true;
        }

        var folder = root;

        foreach (var segment in segments.SkipLast(1))
        {
            folder = Path.Combine(folder, segment);

            if (File.Exists(Path.Combine(folder, ".git")) || Directory.Exists(Path.Combine(folder, ".git")))
            {
                return true;
            }
        }

        return false;
    }

    private static string ProjectName(string projectPath) =>
        Path.GetFileNameWithoutExtension(projectPath);

    private static IReadOnlyList<string> ProjectReferences(string projectPath) =>
        XDocument.Load(projectPath)
            .Descendants("ProjectReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(include => include is not null)
            .Select(include => Path.GetFileNameWithoutExtension(include!.Replace('\\', '/')))
            .ToList();

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Surl.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory);

        return directory!.FullName;
    }
}
