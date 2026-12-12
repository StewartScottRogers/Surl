using System.Text;
using System.Threading.Channels;
using Surl.Cli;
using Surl.ObliviousHttp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--ohttp-gateway</c>, <c>--ohttp-relay</c>, <c>--ohttp-key</c>, <c>--ohttp-seed</c> and <c>--ohttp-relay-insecure</c> as <c>surl</c> composes
/// them (ADR-0215, BL-2681): the gateway and the relays reaching the composed HTTP and HTTP/3 servers, the key file's refusals and the two warnings.
/// Over <see cref="FakeListenerFactory"/> and <see cref="InMemoryOriginConnector"/> with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static readonly byte[] OhttpPrivateKey = Convert.FromHexString("3c168975674b2fa8e465970b79c8dcf09f1c741626480bd4c6162fc5b6a98e1a");

    private const string OhttpRelayReply = "HTTP/1.1 200 OK\r\nContent-Type: message/ohttp-res\r\nContent-Length: 3\r\nConnection: close\r\n\r\nabc";

    private static byte[] OhttpKeyFileBytes => Encoding.ASCII.GetBytes(Convert.ToHexString(OhttpPrivateKey) + "\n");

    private static byte[] OhttpKeyCollectionOfTheFileKey => new OhttpGatewayKey(1, OhttpPrivateKey).WriteKeyCollection();

    private static string OhttpGet(string path) => $"GET {path} HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n";

    private static string OhttpPost(string path, string body) =>
        $"POST {path} HTTP/1.1\r\nHost: x\r\nContent-Type: message/ohttp-req\r\nContent-Length: {body.Length}\r\nCookie: a=b\r\nConnection: close\r\n\r\n{body}";

    private async Task<(string Head, byte[] Body)> OhttpExchangeAsync(string request, Func<string, byte[]>? readFile, Func<AllowedOriginRule, IOriginConnector>? connector, Func<AllowedOriginRule, IOriginTlsConnector>? tlsConnector, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]),
            seams.Seams with
            {
                ReadStartFile = readFile ?? (path => throw new FileNotFoundException(path)),
                CreateOriginConnector = connector,
                CreateOriginTlsConnector = tlsConnector,
            },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;
        var text = Encoding.Latin1.GetString(connection.WrittenBytes);
        var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;

        return (text[..end], connection.WrittenBytes[end..]);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithTheGatewayAndAKeyFile_ServesTheKeyConfigurationOfThatKey()
    {
        var (head, body) = await OhttpExchangeAsync(OhttpGet("/gateway"), _ => OhttpKeyFileBytes, null, null, "--ohttp-gateway", "/gateway", "--ohttp-key", "ohttp.key");

        StringAssert.StartsWith(head, "HTTP/1.1 200 ");
        StringAssert.Contains(head, "Content-Type: application/ohttp-keys");
        CollectionAssert.AreEqual(OhttpKeyCollectionOfTheFileKey, body);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithTheGatewayAndASeed_ServesTheSameKeyConfigurationEveryStartAndADifferentOneForAnotherSeed()
    {
        var (_, first) = await OhttpExchangeAsync(OhttpGet("/.well-known/ohttp-gateway"), null, null, null, "--ohttp-gateway", "/gateway", "--ohttp-seed", "7");
        var (_, second) = await OhttpExchangeAsync(OhttpGet("/.well-known/ohttp-gateway"), null, null, null, "--ohttp-gateway", "/gateway", "--ohttp-seed", "7");
        var (_, other) = await OhttpExchangeAsync(OhttpGet("/gateway"), null, null, null, "--ohttp-gateway", "/gateway", "--ohttp-seed", "8");

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreNotEqual(first, other);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithTheGatewayAndNoKeySource_MakesAKeyFromTheOperatingSystem()
    {
        var (_, first) = await OhttpExchangeAsync(OhttpGet("/gateway"), null, null, null, "--ohttp-gateway", "/gateway");
        var (_, second) = await OhttpExchangeAsync(OhttpGet("/gateway"), null, null, null, "--ohttp-gateway", "/gateway");

        CollectionAssert.AreNotEqual(first, second);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutAnyOhttpOption_AnswersTheGatewayPathAsAnyOtherMissingFile()
    {
        var (head, _) = await OhttpExchangeAsync(OhttpGet("/gateway") + OhttpPost("/relay", "abc"), null, null, null);

        StringAssert.StartsWith(head, "HTTP/1.1 404 ");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithARelay_ForwardsTheSealedPostToTheGatewayOverThePlainConnector()
    {
        var connector = new InMemoryOriginConnector();
        var gateway = new InMemoryConnection([Encoding.Latin1.GetBytes(OhttpRelayReply)], peerHalfClosesWhenExhausted: true);
        connector.ScriptConnection("gateway.test", 8081, gateway);

        var (head, body) = await OhttpExchangeAsync(OhttpPost("/relay", "abc"), null, _ => connector, null, "--ohttp-relay", "/relay=http://gateway.test:8081/gateway");

        StringAssert.StartsWith(head, "HTTP/1.1 200 ");
        StringAssert.Contains(head, "Content-Type: message/ohttp-res");
        Assert.AreEqual("abc", Encoding.ASCII.GetString(body));
        var forwarded = Encoding.Latin1.GetString(gateway.WrittenBytes);
        StringAssert.StartsWith(forwarded, "POST /gateway HTTP/1.1\r\nHost: gateway.test:8081\r\n");
        Assert.DoesNotContain("Cookie", forwarded);
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public async Task ComposeAsync_HttpWithARelayToAnHttpsGateway_UsesTheTlsSeamAndChecksTheCertificateUnlessToldNotTo(bool insecure, bool expectedVerification)
    {
        var tls = new InMemoryOriginTlsConnector();
        tls.ScriptConnection("gateway.test", 443, new InMemoryConnection([Encoding.Latin1.GetBytes(OhttpRelayReply)], peerHalfClosesWhenExhausted: true));
        string[] options = insecure
            ? ["--ohttp-relay", "/relay=https://gateway.test/gateway", "--ohttp-relay-insecure"]
            : ["--ohttp-relay", "/relay=https://gateway.test/gateway"];

        var (head, _) = await OhttpExchangeAsync(OhttpPost("/relay", "abc"), null, null, _ => tls, options);

        StringAssert.StartsWith(head, "HTTP/1.1 200 ");
        var request = tls.Requests.Single();
        Assert.AreEqual("gateway.test", request.ServerName);
        Assert.AreEqual(expectedVerification, request.VerifyCertificate);
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithTheGatewayAndARelay_ServesTheKeysAndTheRelayClaimsItsPath()
    {
        var connector = new InMemoryOriginConnector();

        var keys = await ReplyFieldsToOneOhttpHttp3RequestAsync("/gateway", "GET", connector);
        var relayed = await ReplyFieldsToOneOhttpHttp3RequestAsync("/relay", "POST", connector);

        CollectionAssert.Contains(keys, "content-type: application/ohttp-keys");
        // The client sends no Content-Type, so only the relay answers this path with 415: it is in the HTTP/3 chain.
        CollectionAssert.Contains(relayed, ":status: 415");
    }

    private async Task<List<string>> ReplyFieldsToOneOhttpHttp3RequestAsync(string path, string method, InMemoryOriginConnector connector)
    {
        using var client = new CompositionHttp3QuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--ohttp-gateway", "/gateway", "--ohttp-relay", "/relay=http://gateway.test:8081/gateway", "--self-signed", "--http3", "https://127.0.0.1:0"),
            seams.Seams with { CreateOriginConnector = _ => connector },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await client.GetAsync(path, patience.Token, method);
        var fields = await client.ResponseFieldsAsync(patience.Token);
        await stop.CancelAsync();
        await serve;

        return [.. fields.Where(field => field.Name != "date").Select(field => $"{field.Name}: {field.Value}")];
    }

    [TestMethod]
    [DataRow("not hex at all", "(37) Oblivious HTTP key file ohttp.key must hold one private key as 64 hexadecimal digits")]
    [DataRow("3c168975674b2fa8e465970b79c8dcf09f1c741626480bd4c6162fc5b6a98e", "(37) Oblivious HTTP key file ohttp.key must hold one private key as 64 hexadecimal digits")]
    [DataRow("zz168975674b2fa8e465970b79c8dcf09f1c741626480bd4c6162fc5b6a98e1a", "(37) Oblivious HTTP key file ohttp.key must hold one private key as 64 hexadecimal digits")]
    public async Task ComposeAsync_OhttpKeyFileThatIsNotSixtyFourHexDigits_IsRefusedNamingTheFileNotItsContent(string content, string message)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--ohttp-gateway", "/gateway", "--ohttp-key", "ohttp.key", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { ReadStartFile = _ => Encoding.ASCII.GetBytes(content) },
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        Assert.AreEqual(message, start.Failure.Lines.Single());
    }

    [TestMethod]
    public async Task ComposeAsync_OhttpKeyFileThatCannotBeRead_IsRefusedNamingTheFile()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--ohttp-gateway", "/gateway", "--ohttp-key", "ohttp.key", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { ReadStartFile = _ => throw new IOException("denied") },
            TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        Assert.AreEqual("(37) Could not read Oblivious HTTP key file ohttp.key", start.Failure.Lines.Single());
    }

    [TestMethod]
    public async Task ServeAsync_OhttpSeedAndRelayInsecure_WriteTheirTwoConstantWarnings()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--ohttp-gateway", "/gateway", "--ohttp-seed", "1", "--ohttp-relay", "/relay=https://gateway.test/gateway", "--ohttp-relay-insecure", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>();
        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, bound.SetResult), stop.Token);

        await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        StringAssert.Contains(log.ToString(), "surl: warning: --ohttp-seed makes the Oblivious HTTP gateway key and every response nonce predictable");
        StringAssert.Contains(log.ToString(), "surl: warning: --ohttp-relay-insecure lets the Oblivious HTTP relay trust any gateway certificate");
    }

    [TestMethod]
    public void WriteLooseningWarnings_QuietLogLevelOrNoLoosening_WritesNothing()
    {
        var loosened = StartTestSeams.Parse("--ohttp-gateway", "/gateway", "--ohttp-seed", "1", "--ohttp-relay", "/relay=https://gateway.test/gateway", "--ohttp-relay-insecure", "http://127.0.0.1:0/");
        var quiet = new StringWriter();
        var plain = new StringWriter();

        ObliviousHttpComposition.WriteLooseningWarnings(loosened with { LogLevel = Surl.Output.LogLevel.Error }, quiet);
        ObliviousHttpComposition.WriteLooseningWarnings(StartTestSeams.Parse("--ohttp-gateway", "/gateway", "http://127.0.0.1:0/") with { LogLevel = Surl.Output.LogLevel.Info }, plain);

        Assert.AreEqual(string.Empty, quiet.ToString());
        Assert.AreEqual(string.Empty, plain.ToString());
    }
}
