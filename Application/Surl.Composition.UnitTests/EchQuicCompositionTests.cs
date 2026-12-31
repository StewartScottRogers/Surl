using System.Security.Cryptography;
using Surl.Cli;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>ADR-0240 decision 8: the composed ECH keys reach every QUIC server.</summary>
[TestClass]
public sealed class EchQuicCompositionTests
{
    [TestMethod]
    [DataRow("--http3", "https://127.0.0.1:0/", DisplayName = "HTTP/3")]
    [DataRow("--allow-anonymous", "webtransport://127.0.0.1:0", DisplayName = "WebTransport")]
    [DataRow("--allow-anonymous", "masque://127.0.0.1:0", DisplayName = "MASQUE")]
    public void Compose_EchKeys_GoWithTheQuicCertificate(string option, string listenUrl)
    {
        using var composition = Compose(option, "--self-signed", "--throwaway-ech-key", "public.test", listenUrl);

        Assert.ContainsSingle(composition.QuicCertificate!.EchKeys);
        CollectionAssert.AreEqual(composition.Settings!.EchKeys.ToArray(), composition.QuicCertificate.EchKeys.ToArray());
    }

    [TestMethod]
    public void Compose_EchKeysWithACertificateFile_GoWithTheQuicCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var pem = System.Text.Encoding.ASCII.GetBytes(certificate.ExportCertificatePem() + "\n" + key.ExportPkcs8PrivateKeyPem() + "\n");

        using var composition = ServerTlsComposition.Compose(
            StartTestSeams.Parse("--http3", "--cert", "server.pem", "--throwaway-ech-key", "public.test", "https://127.0.0.1:0/"),
            TimeProvider.System,
            _ => pem);

        Assert.ContainsSingle(composition.QuicCertificate!.EchKeys);
    }

    [TestMethod]
    public void Compose_NoEchOption_TheQuicCertificateHoldsNoKey()
    {
        using var composition = Compose("--http3", "--self-signed", "https://127.0.0.1:0/");

        Assert.IsEmpty(composition.QuicCertificate!.EchKeys);
    }

    [TestMethod]
    public void QuicServers_GiveTheirHandshakeTheCertificatesEchKeys()
    {
        var commandLine = StartTestSeams.Parse("--http3", "--self-signed", "--throwaway-ech-key", "public.test", "https://127.0.0.1:0/");
        using var composition = ServerTlsComposition.Compose(commandLine, TimeProvider.System);
        var certificate = composition.QuicCertificate!;
        var source = new QuicCertificateSource { Certificate = certificate };

        var http3 = SurlServerComposition.ComposeHttp3ProtocolServer(
            commandLine,
            SurlServerComposition.ComposeContentStore(commandLine, TimeProvider.System),
            new AnonymousAuthenticationPolicy(),
            certificate,
            [],
            TimeProvider.System,
            null,
            null,
            null,
            null);

        CollectionAssert.AreEqual(certificate.EchKeys.ToArray(), http3.EchKeys.ToArray());
        CollectionAssert.AreEqual(certificate.EchKeys.ToArray(), ExtendedProtocolServers.WebTransportCertificateFrom(source)!.EchKeys.ToArray());
        CollectionAssert.AreEqual(certificate.EchKeys.ToArray(), ExtendedProtocolServers.MasqueCertificateFrom(source)!.EchKeys.ToArray());
        Assert.IsNull(ExtendedProtocolServers.WebTransportCertificateFrom(new QuicCertificateSource()));
        Assert.IsNull(ExtendedProtocolServers.MasqueCertificateFrom(new QuicCertificateSource()));
    }

    private static ServerTlsComposition Compose(params string[] arguments) =>
        ServerTlsComposition.Compose(
            Surl.Cli.CommandLineParser.Parse(arguments, ["webtransport", "masque"]).CommandLine ?? throw new AssertFailedException("The command line was refused."),
            TimeProvider.System);
}
