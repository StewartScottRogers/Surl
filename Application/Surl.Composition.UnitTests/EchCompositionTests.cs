using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Text;
using Surl.Cli;
using Surl.Cryptography.Hpke;
using Surl.Networking;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Tls13;

namespace Surl.Composition;

/// <summary>ADR-0240 decisions 1 to 4: the ECH options composed into the server TLS settings, and the start line.</summary>
[TestClass]
public sealed class EchCompositionTests
{
    private const string ListenUrlText = "https://127.0.0.1:0/";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Compose_NoEchOption_HoldsNoKeyAndReportsNothing()
    {
        using var composition = Compose(StartTestSeams.Parse("--self-signed", ListenUrlText));
        using var log = new StringWriter();

        composition.WriteStartLines(LogLevel.Verbose, log);

        Assert.IsEmpty(composition.Settings!.EchKeys);
        Assert.IsNull(composition.EchConfigListBase64);
        Assert.AreEqual(string.Empty, log.ToString());
    }

    [TestMethod]
    public void Compose_EchKeyFiles_HoldsTheirKeysInTheOrderGiven()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["first.pem"] = KeyFile(1, "one.test"),
            ["second.pem"] = KeyFile(2, "two.test"),
        };

        using var composition = Compose(
            StartTestSeams.Parse("--self-signed", "--ech-key", "first.pem", "--ech-key", "second.pem", ListenUrlText), path => files[path]);

        var keys = composition.Settings!.EchKeys;
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, keys.Select(key => key.Config.Contents!.ConfigId).ToArray());
        Assert.AreEqual(Base64ListOf(keys), composition.EchConfigListBase64);
    }

    [TestMethod]
    public void Compose_ThrowawayEchKey_HoldsAKeyForThePublicName()
    {
        using var composition = Compose(StartTestSeams.Parse("--self-signed", "--throwaway-ech-key", "public.test", ListenUrlText));

        var keys = composition.Settings!.EchKeys;
        Assert.AreEqual("public.test", Assert.ContainsSingle(keys).Config.Contents!.PublicName);
        Assert.AreEqual(Base64ListOf(keys), composition.EchConfigListBase64);
    }

    [TestMethod]
    public void Compose_ThrowawayEchKeyTwice_MakesADifferentKeyEachStart()
    {
        var commandLine = StartTestSeams.Parse("--self-signed", "--throwaway-ech-key", "public.test", ListenUrlText);
        using var first = Compose(commandLine);
        using var second = Compose(commandLine);

        Assert.AreNotEqual(first.EchConfigListBase64, second.EchConfigListBase64);
    }

    [TestMethod]
    public void Compose_NoListenUrlNeedsTls_NeverReadsTheKeyFile()
    {
        using var composition = Compose(
            StartTestSeams.Parse("--ech-key", "absent.pem", "http://127.0.0.1:0/"), _ => throw new AssertFailedException("read"));

        Assert.IsNull(composition.Settings);
        Assert.IsNull(composition.EchConfigListBase64);
    }

    [TestMethod]
    [DataRow(LogLevel.Info)]
    [DataRow(LogLevel.Verbose)]
    public void WriteStartLines_FromInfoUp_WritesTheWholeListNamingTheFirstPublicName(LogLevel logLevel)
    {
        using var composition = Compose(
            StartTestSeams.Parse("--self-signed", "--throwaway-ech-key", "public.test", ListenUrlText));
        using var log = new StringWriter();

        composition.WriteStartLines(logLevel, log);

        Assert.AreEqual(
            $"surl: ECH configuration list (public name public.test): {composition.EchConfigListBase64}{Environment.NewLine}",
            log.ToString());
    }

    [TestMethod]
    public void WriteStartLines_BelowInfo_WritesNothing()
    {
        using var composition = Compose(StartTestSeams.Parse("--self-signed", "--throwaway-ech-key", "public.test", ListenUrlText));
        using var log = new StringWriter();

        composition.WriteStartLines(LogLevel.Error, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    [TestMethod]
    [DataRow("missing", "(58) Could not load the ECH key: Cannot read the --ech-key file 'ech.pem'.")]
    [DataRow("malformed", "(58) Could not load the ECH key: ")]
    public async Task ComposeAsync_KeyFileThatCannotServe_EndsTheStartWithCertificateProblem(string fault, string expectedStart)
    {
        var seams = new StartTestSeams().Seams with
        {
            ReadStartFile = _ => fault == "missing" ? throw new FileNotFoundException("absent") : Encoding.ASCII.GetBytes("not a key file"),
        };

        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--self-signed", "--ech-key", "ech.pem", ListenUrlText), seams, TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CertificateProblem, start.Failure!.ExitCode);
        StringAssert.StartsWith(Assert.ContainsSingle(start.Failure.Lines), expectedStart);
    }

    [TestMethod]
    public async Task ComposeAsync_ThrowawayEchKey_GivesTheServingTheListAndWritesItBeforeTheStatusLine()
    {
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--self-signed", "--throwaway-ech-key", "public.test", ListenUrlText),
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;

        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, _ => bound.SetResult()), stop.Token);
        await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        var line = $"surl: ECH configuration list (public name public.test): {serving.EchConfigListBase64}{Environment.NewLine}";
        StringAssert.Contains(log.ToString(), line);
        Assert.IsTrue(log.ToString().IndexOf(line, StringComparison.Ordinal) < log.ToString().IndexOf("Listening on", StringComparison.Ordinal));
    }

    private static ServerTlsComposition Compose(SurlCommandLine commandLine, Func<string, byte[]>? readFile = null) =>
        ServerTlsComposition.Compose(commandLine, TimeProvider.System, readFile);

    private static string Base64ListOf(IReadOnlyList<EchServerKey> keys) =>
        Convert.ToBase64String(EchConfigList.Write(keys.Select(key => key.Config)));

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
