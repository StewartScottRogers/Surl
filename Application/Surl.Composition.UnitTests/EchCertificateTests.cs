using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Cli;
using Surl.Cryptography.Hpke;
using Surl.Output;
using Surl.Tls13;

namespace Surl.Composition;

/// <summary>
/// ADR-0240 decision 6: the throwaway certificate names every served <c>public_name</c>, and a <c>--cert</c>
/// certificate that does not cover one is warned about at start.
/// </summary>
[TestClass]
public sealed class EchCertificateTests
{
    private const string ListenUrlText = "https://127.0.0.1:0/";

    private const string WarningStart = "surl: warning: the --cert certificate does not cover the ECH public name ";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Compose_SelfSignedWithEchKeys_NamesTheListenHostsAndEveryPublicName()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["first.pem"] = KeyFile(1, "one.test"),
            ["second.pem"] = KeyFile(2, "two.test"),
        };

        using var composition = Compose(
            StartTestSeams.Parse("--self-signed", "--ech-key", "first.pem", "--ech-key", "second.pem", "https://listen.test:0/"),
            path => files[path]);

        using var certificate = X509Certificate2.CreateFromPem(composition.ThrowawayCertificatePem!);
        Assert.IsTrue(certificate.MatchesHostname("listen.test"));
        Assert.IsTrue(certificate.MatchesHostname("one.test"));
        Assert.IsTrue(certificate.MatchesHostname("two.test"));
    }

    [TestMethod]
    [DataRow("bad..name")]
    [DataRow("10.1.2.3")]
    [DataRow("n\u00e4me.test")]
    public void Compose_SelfSignedWithAKeyFileNamingNoHostName_MakesTheCertificateWithoutIt(string publicName)
    {
        using var composition = Compose(
            StartTestSeams.Parse("--self-signed", "--ech-key", "ech.pem", ListenUrlText), _ => KeyFile(1, publicName));

        using var certificate = X509Certificate2.CreateFromPem(composition.ThrowawayCertificatePem!);
        var names = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().Single();
        CollectionAssert.AreEqual(new[] { "localhost" }, names.EnumerateDnsNames().ToArray());
        CollectionAssert.DoesNotContain(names.EnumerateIPAddresses().Select(address => address.ToString()).ToArray(), "10.1.2.3");
    }

    [TestMethod]
    [DataRow(LogLevel.Info)]
    [DataRow(LogLevel.Verbose)]
    public void WriteStartLines_CertificateCoveringNoPublicName_WarnsForEachNameOnce(LogLevel logLevel)
    {
        using var certificates = TestCertificateFiles.Create();
        var files = new Dictionary<string, byte[]>
        {
            ["first.pem"] = KeyFile(1, "one.test"),
            ["second.pem"] = KeyFile(2, "bad..name"),
            ["third.pem"] = KeyFile(3, "ONE.test"),
        };

        using var composition = Compose(
            CertificateCommandLine(certificates, "--ech-key", "first.pem", "--ech-key", "second.pem", "--ech-key", "third.pem"),
            path => files.TryGetValue(path, out var bytes) ? bytes : File.ReadAllBytes(path));
        using var log = new StringWriter();

        composition.WriteStartLines(logLevel, log);

        var warnings = log.ToString().Split(Environment.NewLine).Where(line => line.StartsWith(WarningStart, StringComparison.Ordinal)).ToArray();
        CollectionAssert.AreEqual(
            new[]
            {
                WarningStart + "one.test; a client whose ECH offer is rejected will refuse it",
                WarningStart + "bad..name; a client whose ECH offer is rejected will refuse it",
            },
            warnings);
    }

    [TestMethod]
    public void WriteStartLines_CertificateCoveringNoPublicNameBelowInfo_WritesNothing()
    {
        using var certificates = TestCertificateFiles.Create();
        using var composition = Compose(CertificateCommandLine(certificates, "--throwaway-ech-key", "public.test"));
        using var log = new StringWriter();

        composition.WriteStartLines(LogLevel.Error, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    [TestMethod]
    public void WriteStartLines_CertificateNamingThePublicName_DoesNotWarn()
    {
        using var certificates = TestCertificateFiles.Create();
        using var key = RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=covering", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("public.test");
        request.CertificateExtensions.Add(names.Build());
        using var covering = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(1));
        File.WriteAllText(certificates.CertificateFile, covering.ExportCertificatePem());
        File.WriteAllText(certificates.KeyFile, key.ExportPkcs8PrivateKeyPem());
        using var composition = Compose(CertificateCommandLine(certificates, "--throwaway-ech-key", "public.test"));
        using var log = new StringWriter();

        composition.WriteStartLines(LogLevel.Verbose, log);

        Assert.DoesNotContain(WarningStart, log.ToString());
    }

    [TestMethod]
    public async Task ComposeAsync_CertificateCoveringNoPublicName_StillStartsAndWarnsBeforeTheStatusLine()
    {
        using var certificates = TestCertificateFiles.Create();
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = await SurlServerComposition.ComposeAsync(
            CertificateCommandLine(certificates, "--throwaway-ech-key", "public.test"),
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;

        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, _ => bound.SetResult()), stop.Token);
        await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        var warning = log.ToString().IndexOf(WarningStart + "public.test", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, warning, log.ToString());
        Assert.IsLessThan(log.ToString().IndexOf("Listening on", StringComparison.Ordinal), warning);
    }

    private static SurlCommandLine CertificateCommandLine(TestCertificateFiles certificates, params string[] options) =>
        StartTestSeams.Parse(["--cert", certificates.CertificateFile, "--key", certificates.KeyFile, .. options, ListenUrlText]);

    private static ServerTlsComposition Compose(SurlCommandLine commandLine, Func<string, byte[]>? readFile = null) =>
        ServerTlsComposition.Compose(commandLine, TimeProvider.System, readFile);

    // The RFC 9934 file of a key generated here: a PKCS #8 X25519 key, then its one configuration.
    private static byte[] KeyFile(byte configId, string publicName)
    {
        var privateKey = RandomNumberGenerator.GetBytes(HpkeBaseMode.KeySize);
        var config = EchConfig.Create(new EchConfigContents(
            configId, 0x0020, HpkeBaseMode.ComputePublicKey(privateKey), [new EchCipherSuite(1, 1)], 64, publicName, []));

        var wrapped = new AsnWriter(AsnEncodingRules.DER);
        wrapped.WriteOctetString(privateKey);
        var pkcs8 = new AsnWriter(AsnEncodingRules.DER);
        using (pkcs8.PushSequence())
        {
            pkcs8.WriteInteger(0);
            using (pkcs8.PushSequence())
            {
                pkcs8.WriteObjectIdentifier("1.3.101.110");
            }

            pkcs8.WriteOctetString(wrapped.Encode());
        }

        var text = new string(PemEncoding.Write("PRIVATE KEY", pkcs8.Encode())) + "\n"
            + new string(PemEncoding.Write("ECHCONFIG", EchConfigList.Write([config]))) + "\n";

        return Encoding.ASCII.GetBytes(text);
    }
}
