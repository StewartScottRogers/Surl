using System.Text;
using Surl.Cli;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--odoh-target</c>, <c>--odoh-proxy</c>, <c>--odoh-key</c>, <c>--odoh-seed</c> and <c>--odoh-proxy-insecure</c> as <c>surl</c>
/// composes them (ADR-0222, BL-2734): the configuration, a sealed query answered from the zones, the proxy over the outbound TLS seam,
/// the key file's refusals and the two warnings. Over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string OdohListenUrl = "dns://127.0.0.1:5300";

    private static readonly byte[] OdohZoneAnswerAddress = [192, 0, 2, 1];

    private static readonly string OdohZone =
        "$TTL 3600\n@ IN SOA ns.test. host.test. 1 7200 3600 1209600 300\na IN A 192.0.2.1\n";

    private static byte[] OdohKeyFile => Encoding.ASCII.GetBytes(Convert.ToHexString(ObliviousDohTestClient.TargetPrivateKey) + "\n");

    private static SurlCommandLine OdohCommandLine(params string[] options) =>
        CommandLineParser.Parse(["--dns-transport", "https", "--self-signed", .. options, OdohListenUrl], ["dns"]).CommandLine
            ?? throw new AssertFailedException("The command line was refused.");

    private async Task<(ComposedServing Serving, FakeListenerFactory Factory)> ComposeOdohAsync(
        SurlCommandLine commandLine, Func<AllowedOriginRule, IOriginTlsConnector>? createTlsConnector = null, Func<string, byte[]>? readFile = null)
    {
        var factory = new FakeListenerFactory();
        var start = await SurlServerComposition.ComposeAsync(
            commandLine,
            new StartTestSeams(factory).Seams with
            {
                AreExtensionsTurnedOn = true,
                ReadStartFile = readFile ?? (_ => OdohKeyFile),
                CreateOriginTlsConnector = createTlsConnector,
            },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        await start.Serving!.Stores.SeedZoneAsync("test", OdohZone, TestContext.CancellationToken);

        return (start.Serving, factory);
    }

    private async Task<byte[]> OdohSendAsync(FakeListenerFactory factory, string head, byte[]? body = null)
    {
        var request = Encoding.ASCII.GetBytes(head).Concat(body ?? []).ToArray();
        var connection = new FakeConnection(request);
        await factory.ConnectionsFor(OdohListenUrl).WriteAsync(connection, TestContext.CancellationToken);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);

        return connection.WrittenBytes;
    }

    private static (string Head, byte[] Body) OdohSplit(byte[] response)
    {
        var text = Encoding.Latin1.GetString(response);
        var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;

        return (text[..end], response[end..]);
    }

    private static string OdohPost(string target, int length) =>
        $"POST {target} HTTP/1.1\r\nHost: x\r\nContent-Type: application/oblivious-dns-message\r\nContent-Length: {length}\r\nConnection: close\r\n\r\n";

    private static byte[] OdohKeyId() =>
        ObliviousDohConfigs.ComputeKeyId(ObliviousDohConfigs.WriteContents(ObliviousDohTestClient.TargetPublicKey));

    private static (byte[] Plaintext, byte[] Body, Surl.Cryptography.Hpke.HpkeContext Context) OdohSealedQuery()
    {
        var plaintext = ObliviousDohTestClient.Plaintext(ObliviousDohTestClient.QueryBytes, []);
        var sealedQuery = ObliviousDohTestClient.SealQuery(OdohKeyId(), plaintext, out var context);

        return (plaintext, sealedQuery, context);
    }

    private static void AssertOpensToTheZoneAnswer(byte[] responseBody, Surl.Cryptography.Hpke.HpkeContext context, byte[] queryPlaintext)
    {
        var opened = ObliviousDohTestClient.OpenResponse(responseBody, context, queryPlaintext);

        Assert.IsNotNull(opened);
        var length = (opened[0] << 8) | opened[1];
        var dnsAnswer = opened[2..(2 + length)];
        CollectionAssert.AreEqual(OdohZoneAnswerAddress, dnsAnswer[^4..]);
    }

    [TestMethod]
    public async Task ServeAsync_OdohTarget_ServesTheConfigsOfItsKeyAtTheWellKnownPath()
    {
        var (serving, factory) = await ComposeOdohAsync(OdohCommandLine("--odoh-target", "--odoh-key", "odoh.key"));
        await using var _ = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        var (head, body) = OdohSplit(await OdohSendAsync(factory, "GET /.well-known/odohconfigs HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        await stop.CancelAsync();
        await serve;

        StringAssert.StartsWith(head, "HTTP/1.1 200");
        CollectionAssert.AreEqual(ObliviousDohConfigs.Write(ObliviousDohTestClient.TargetPublicKey), body);
    }

    [TestMethod]
    public async Task ServeAsync_NoOdohTarget_AnswersTheConfigsPathNotFound()
    {
        var (serving, factory) = await ComposeOdohAsync(OdohCommandLine());
        await using var _ = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        var (head, _) = OdohSplit(await OdohSendAsync(factory, "GET /.well-known/odohconfigs HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        await stop.CancelAsync();
        await serve;

        StringAssert.StartsWith(head, "HTTP/1.1 404");
    }

    [TestMethod]
    public async Task ServeAsync_OdohTarget_AnswersASealedQueryFromTheZones()
    {
        var (serving, factory) = await ComposeOdohAsync(OdohCommandLine("--odoh-target", "--odoh-key", "odoh.key"));
        await using var _ = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var (plaintext, sealedQuery, context) = OdohSealedQuery();

        var (head, body) = OdohSplit(await OdohSendAsync(factory, OdohPost("/dns-query", sealedQuery.Length), sealedQuery));
        await stop.CancelAsync();
        await serve;

        StringAssert.StartsWith(head, "HTTP/1.1 200");
        AssertOpensToTheZoneAnswer(body, context, plaintext);
    }

    [TestMethod]
    public async Task ServeAsync_OdohSeed_GivesTheSameConfigsOnEveryStart()
    {
        var configs = new List<byte[]>();
        for (var start = 0; start < 2; start++)
        {
            var (serving, factory) = await ComposeOdohAsync(OdohCommandLine("--odoh-target", "--odoh-seed", "7"));
            await using var _ = serving;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
            var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

            configs.Add(OdohSplit(await OdohSendAsync(factory, "GET /.well-known/odohconfigs HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n")).Body);
            await stop.CancelAsync();
            await serve;
        }

        CollectionAssert.AreEqual(configs[0], configs[1]);
        CollectionAssert.AreNotEqual(ObliviousDohConfigs.Write(ObliviousDohTestClient.TargetPublicKey), configs[0]);
    }

    [TestMethod]
    public async Task ServeAsync_OdohProxy_ForwardsASealedQueryToTheTargetAndRelaysTheZoneAnswer()
    {
        var (plaintext, sealedQuery, context) = OdohSealedQuery();
        var connector = new InMemoryOriginTlsConnector();
        var (serving, factory) = await ComposeOdohAsync(
            OdohCommandLine("--odoh-target", "--odoh-key", "odoh.key", "--odoh-proxy", "--odoh-proxy-insecure"), _ => connector);
        await using var _ = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var targetAnswer = OdohSplit(await OdohSendAsync(factory, OdohPost("/dns-query", sealedQuery.Length), sealedQuery)).Body;
        var targetReply = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: application/oblivious-dns-message\r\nContent-Length: {targetAnswer.Length}\r\nConnection: close\r\n\r\n").Concat(targetAnswer).ToArray();
        connector.ScriptConnection("target.test", 443, new InMemoryConnection([targetReply]));

        var (head, body) = OdohSplit(await OdohSendAsync(
            factory, OdohPost("/odoh-proxy?targethost=target.test&targetpath=/dns-query", sealedQuery.Length), sealedQuery));
        await stop.CancelAsync();
        await serve;

        StringAssert.StartsWith(head, "HTTP/1.1 200");
        StringAssert.Contains(head, "Proxy-Status: surl; received-status=200");
        AssertOpensToTheZoneAnswer(body, context, plaintext);
        var request = connector.Requests.Single();
        Assert.AreEqual(("target.test", 443, "target.test"), (request.Host, request.Port, request.ServerName));
        Assert.IsFalse(request.VerifyCertificate);
    }

    [TestMethod]
    public async Task ServeAsync_OdohProxyWithoutInsecure_VerifiesTheTargetCertificate()
    {
        var connector = new InMemoryOriginTlsConnector().ScriptFailure("target.test", 443, OriginConnectionFailure.TlsHandshakeFailed);
        var (serving, factory) = await ComposeOdohAsync(OdohCommandLine("--odoh-proxy"), _ => connector);
        await using var _ = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        var (head, _) = OdohSplit(await OdohSendAsync(
            factory, OdohPost("/odoh-proxy?targethost=target.test&targetpath=/dns-query", 3), [1, 2, 3]));
        await stop.CancelAsync();
        await serve;

        StringAssert.StartsWith(head, "HTTP/1.1 502");
        StringAssert.Contains(head, "error=tls_protocol_error");
        Assert.IsTrue(connector.Requests.Single().VerifyCertificate);
    }

    [TestMethod]
    public async Task ServeAsync_OdohProxyOnTheDefaultConnector_RefusesATargetOutsideLoopback()
    {
        var (serving, factory) = await ComposeOdohAsync(OdohCommandLine("--odoh-proxy"));
        await using var _ = serving;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        var (head, _) = OdohSplit(await OdohSendAsync(
            factory, OdohPost("/odoh-proxy?targethost=192.0.2.1&targetpath=/dns-query", 3), [1, 2, 3]));
        await stop.CancelAsync();
        await serve;

        StringAssert.StartsWith(head, "HTTP/1.1 403");
    }

    [TestMethod]
    public async Task ComposeAsync_OdohKeyFileThatCannotBeRead_IsCouldNotReadFileNamingTheFile()
    {
        var start = await SurlServerComposition.ComposeAsync(
            OdohCommandLine("--odoh-target", "--odoh-key", "odoh.key"),
            new StartTestSeams().Seams with { AreExtensionsTurnedOn = true, ReadStartFile = _ => throw new FileNotFoundException("odoh.key") },
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        Assert.AreEqual("(37) Could not read Oblivious DoH key file odoh.key", start.Failure.Lines.Single());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not hexadecimal")]
    [DataRow("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c")]
    [DataRow("zz076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a")]
    public async Task ComposeAsync_OdohKeyFileThatIsNotSixtyFourHexDigits_IsRefusedNamingTheFileNotItsContent(string content)
    {
        var start = await SurlServerComposition.ComposeAsync(
            OdohCommandLine("--odoh-target", "--odoh-key", "odoh.key"),
            new StartTestSeams().Seams with { AreExtensionsTurnedOn = true, ReadStartFile = _ => Encoding.ASCII.GetBytes(content) },
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        Assert.AreEqual("(37) Oblivious DoH key file odoh.key must hold one private key as 64 hexadecimal digits", start.Failure.Lines.Single());
    }

    [TestMethod]
    public async Task ServeAsync_OdohSeedAndInsecure_WriteTheirTwoConstantWarnings()
    {
        var (serving, _) = await ComposeOdohAsync(OdohCommandLine("--odoh-target", "--odoh-seed", "1", "--odoh-proxy", "--odoh-proxy-insecure"));
        await using var _ = serving;
        var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>();
        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, bound.SetResult), stop.Token);

        await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        StringAssert.Contains(log.ToString(), "surl: warning: --odoh-seed makes the Oblivious DoH key and every response nonce predictable");
        StringAssert.Contains(log.ToString(), "surl: warning: --odoh-proxy-insecure lets the Oblivious DoH proxy trust any target certificate");
    }

    [TestMethod]
    public async Task ServeAsync_QuietLogLevel_WritesNoOdohWarning()
    {
        var commandLine = OdohCommandLine("--odoh-target", "--odoh-seed", "1", "--odoh-proxy", "--odoh-proxy-insecure") with { LogLevel = Surl.Output.LogLevel.Error };
        var log = new StringWriter();

        ObliviousDohComposition.WriteLooseningWarnings(commandLine, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }
}
