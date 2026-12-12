using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Surl.Cryptography.BlindRsa;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The Privacy Pass options reaching the composed HTTP and HTTP/3 servers (ADR-0224, BL-2750): the issuer, the origin on chosen paths, the key files
/// read before the lock, the key ID status line and the seed's warning, over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string PrivacyPassHost = "x";

    private const string PrivacyPassIssuerName = "issuer.example";

    private static byte[] PrivacyPassKeyBytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string NewIssuerKeyPem()
    {
        using var rsa = RSA.Create(2048);

        return rsa.ExportPkcs8PrivateKeyPem();
    }

    private static string GetRequest(string path, string? authorization = null, bool close = false) =>
        $"GET {path} HTTP/1.1\r\nHost: {PrivacyPassHost}\r\n"
        + (authorization is null ? string.Empty : $"Authorization: {authorization}\r\n")
        + (close ? "Connection: close\r\n" : string.Empty)
        + "\r\n";

    /// <summary>A token for <paramref name="path"/> of the instance whose issuer key is <paramref name="keyPem"/> and issuer name is <see cref="PrivacyPassIssuerName"/>, made with no HTTP exchange.</summary>
    private static string AuthorizationFor(string keyPem, string path)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(keyPem);
        var parameters = rsa.ExportParameters(includePrivateParameters: true);
        var issuer = new TokenIssuer(BlindRsaPrivateKey.FromPrimes(ToInteger(parameters.P!), ToInteger(parameters.Q!), 65537));
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(PrivacyPassIssuerName, path, PrivacyPassHost, out var challenge));
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(1, "test"));
        var pending = requester.BeginIssuance(challenge!, issuer.TokenKey);
        Assert.AreEqual(IssuanceFault.None, issuer.Issue(pending.Request.Encode(), out var response));
        Assert.IsTrue(requester.TryFinishIssuance(pending, response, out var token));

        return PrivateTokenHeaders.FormatAuthorization(token!);
    }

    private static BigInteger ToInteger(byte[] bytes) => new(bytes, isUnsigned: true, isBigEndian: true);

    private async Task<string> ReplyToHttpRequestsAsync(string requests, Func<string, byte[]>? readFile, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(requests));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]),
            seams.Seams with { ReadStartFile = readFile ?? (path => throw new FileNotFoundException(path)) },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.ASCII.GetString(connection.WrittenBytes);
    }

    private static string[] Replies(string reply) =>
        reply.Split("HTTP/1.1 ", StringSplitOptions.RemoveEmptyEntries);

    private async Task<(string Log, SurlStartFailure? Failure)> StartAndReadStatusAsync(Func<string, byte[]>? readFile, params string[] options)
    {
        var seams = new StartTestSeams();
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]),
            seams.Seams with { ReadStartFile = readFile ?? (path => throw new FileNotFoundException(path)) },
            TestContext.CancellationToken);
        if (start.Failure is not null)
        {
            return (string.Empty, start.Failure);
        }

        await using var serving = start.Serving!;
        var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        await serving.ServeAsync(StartTestSeams.Outputs(log, _ => stop.Cancel()), stop.Token);

        return (log.ToString(), null);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithTheIssuerAndAChosenPath_ServesTheDirectoryAndChallengesThePath()
    {
        var reply = await ReplyToHttpRequestsAsync(
            GetRequest("/.well-known/private-token-issuer-directory") + GetRequest("/hello.txt", close: true),
            readFile: null,
            "--privacy-pass-issuer", "--require-private-token", "/hello.txt");

        var replies = Replies(reply);
        StringAssert.StartsWith(replies[0], "200 ");
        StringAssert.Contains(replies[0], "application/private-token-issuer-directory");
        StringAssert.Contains(replies[0], "\"issuer-request-uri\":\"/privacy-pass/token-request\"");
        StringAssert.StartsWith(replies[1], "401 ");
        StringAssert.Contains(replies[1], "WWW-Authenticate: PrivateToken challenge=\"");
        StringAssert.Contains(replies[1], "token-key=\"");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpIssuerAtAChosenPath_AnswersItsOwnPathAndNotTheDefault()
    {
        var own = await ReplyToHttpRequestsAsync(
            GetRequest("/tokens", close: true), readFile: null, "--privacy-pass-issuer", "--privacy-pass-issuer-path", "/tokens");
        var theDefault = await ReplyToHttpRequestsAsync(
            GetRequest("/privacy-pass/token-request", close: true), readFile: null, "--privacy-pass-issuer", "--privacy-pass-issuer-path", "/tokens");

        StringAssert.StartsWith(own, "HTTP/1.1 405 ");
        StringAssert.StartsWith(theDefault, "HTTP/1.1 404 ");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithAKeyFile_AcceptsATokenOnceAndRefusesItTheSecondTime()
    {
        var keyPem = NewIssuerKeyPem();
        var authorization = AuthorizationFor(keyPem, "/hello.txt");

        var reply = await ReplyToHttpRequestsAsync(
            GetRequest("/hello.txt", authorization) + GetRequest("/hello.txt", authorization) + GetRequest("/other.txt", authorization) + GetRequest("/hello.txt", close: true),
            path => path == "issuer.pem" ? PrivacyPassKeyBytes(keyPem) : throw new FileNotFoundException(path),
            "--privacy-pass-issuer", "--privacy-pass-key", "issuer.pem", "--privacy-pass-issuer-name", PrivacyPassIssuerName, "--require-private-token", "/hello.txt");

        var replies = Replies(reply);
        StringAssert.StartsWith(replies[0], "404 ");
        StringAssert.StartsWith(replies[1], "401 ");
        StringAssert.StartsWith(replies[2], "404 ");
        StringAssert.StartsWith(replies[3], "401 ");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpOriginOverATokenKeyFile_ChallengesWithThatKeyAndTakesItsTokens()
    {
        var keyPem = NewIssuerKeyPem();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(keyPem);
        var tokenKeyText = rsa.ExportSubjectPublicKeyInfoPem();
        var authorization = AuthorizationFor(keyPem, "/a/b");

        var reply = await ReplyToHttpRequestsAsync(
            GetRequest("/a/b", authorization) + GetRequest("/a/b", close: true),
            path => path == "token-key.pem" ? PrivacyPassKeyBytes(tokenKeyText) : throw new FileNotFoundException(path),
            "--privacy-pass-token-key", "token-key.pem", "--privacy-pass-issuer-name", PrivacyPassIssuerName, "--require-private-token", "/a/");

        var replies = Replies(reply);
        StringAssert.StartsWith(replies[0], "404 ");
        StringAssert.StartsWith(replies[1], "401 ");
        Assert.DoesNotContain("private-token-issuer-directory", replies[1]);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutThePrivacyPassOptions_AnswersAsBefore()
    {
        var reply = await ReplyToHttpRequestsAsync(
            GetRequest("/.well-known/private-token-issuer-directory") + GetRequest("/hello.txt", close: true), readFile: null);

        var replies = Replies(reply);
        StringAssert.StartsWith(replies[0], "404 ");
        StringAssert.StartsWith(replies[1], "404 ");
        Assert.DoesNotContain("PrivateToken", reply);
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithTheIssuerAndAChosenPath_ChallengesThePathAndServesTheDirectory()
    {
        var challengeFields = await ReplyFieldsToOnePrivacyPassHttp3GetAsync("/hello.txt");
        var directoryFields = await ReplyFieldsToOnePrivacyPassHttp3GetAsync("/.well-known/private-token-issuer-directory");

        CollectionAssert.Contains(challengeFields, ":status: 401");
        Assert.IsTrue(challengeFields.Any(field => field.StartsWith("www-authenticate: PrivateToken challenge=\"", StringComparison.Ordinal)));
        CollectionAssert.Contains(directoryFields, ":status: 200");
        CollectionAssert.Contains(directoryFields, "content-type: application/private-token-issuer-directory");
    }

    private async Task<List<string>> ReplyFieldsToOnePrivacyPassHttp3GetAsync(string path)
    {
        using var client = new CompositionHttp3QuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--privacy-pass-issuer", "--require-private-token", "/hello.txt", "--self-signed", "--http3", "https://127.0.0.1:0"),
            seams.Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await client.GetAsync(path, patience.Token);
        var fields = await client.ResponseFieldsAsync(patience.Token);
        await stop.CancelAsync();
        await serve;

        return [.. fields.Where(field => field.Name != "date").Select(field => $"{field.Name}: {field.Value}")];
    }

    [TestMethod]
    public async Task ComposeAsync_IssuerWithAKeyMadeAtStart_NamesItsKeyIdAfterTheListeningLine()
    {
        var (log, failure) = await StartAndReadStatusAsync(readFile: null, "--privacy-pass-issuer");

        Assert.IsNull(failure);
        var lines = log.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).SelectMany(line => line.Split('\n', StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var keyIdLine = lines.Single(line => line.StartsWith("privacy pass issuer key id ", StringComparison.Ordinal));
        Assert.AreEqual("privacy pass issuer key id ".Length + 64, keyIdLine.Length);
        Assert.IsGreaterThan(Array.FindIndex(lines, line => line.StartsWith("Listening on ", StringComparison.Ordinal)), Array.IndexOf(lines, keyIdLine));
        Assert.DoesNotContain("warning", log);
    }

    [TestMethod]
    public async Task ComposeAsync_IssuerWithAKeyFile_WritesNoKeyIdLine()
    {
        var keyPem = NewIssuerKeyPem();

        var (log, failure) = await StartAndReadStatusAsync(_ => PrivacyPassKeyBytes(keyPem), "--privacy-pass-issuer", "--privacy-pass-key", "issuer.pem");

        Assert.IsNull(failure);
        Assert.DoesNotContain("key id", log);
    }

    [TestMethod]
    public async Task ComposeAsync_OriginOnly_WritesNoKeyIdLine()
    {
        var keyPem = NewIssuerKeyPem();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(keyPem);
        var tokenKeyText = rsa.ExportSubjectPublicKeyInfoPem();

        var (log, failure) = await StartAndReadStatusAsync(_ => PrivacyPassKeyBytes(tokenKeyText), "--privacy-pass-token-key", "k.pem", "--require-private-token", "/a");

        Assert.IsNull(failure);
        Assert.DoesNotContain("key id", log);
    }

    [TestMethod]
    public async Task ComposeAsync_SeededIssuer_WritesTheWarningAndTheSameKeyIdEveryTime()
    {
        var (first, _) = await StartAndReadStatusAsync(readFile: null, "--privacy-pass-issuer", "--privacy-pass-seed", "7");
        var (second, _) = await StartAndReadStatusAsync(readFile: null, "--privacy-pass-issuer", "--privacy-pass-seed", "7");

        StringAssert.Contains(first, PrivacyPassComposition.SeedWarning);
        StringAssert.Contains(first, "privacy pass issuer key id FF9A01ABB1A1DE1DE688B6F40F3ADC89AB0A57A483C55635353E01F4D966B8A1");
        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public async Task ComposeAsync_SeededIssuerBelowTheInfoLevel_WritesNoWarning()
    {
        var (log, _) = await StartAndReadStatusAsync(readFile: null, "-s", "--privacy-pass-issuer", "--privacy-pass-seed", "7");

        Assert.DoesNotContain("warning", log);
    }

    [TestMethod]
    public async Task ComposeAsync_KeyFileThatCannotBeRead_IsExitThirtySevenNamingTheFile()
    {
        var (_, failure) = await StartAndReadStatusAsync(path => throw new IOException(path), "--privacy-pass-issuer", "--privacy-pass-key", "issuer.pem");

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, failure!.ExitCode);
        Assert.AreEqual("(37) Could not read Privacy Pass key file issuer.pem", failure.Lines[0]);
    }

    [TestMethod]
    public async Task ComposeAsync_TokenKeyFileThatIsNotAllowedToBeRead_IsExitThirtySeven()
    {
        var (_, failure) = await StartAndReadStatusAsync(path => throw new UnauthorizedAccessException(path), "--privacy-pass-token-key", "k.pem", "--require-private-token", "/a");

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, failure!.ExitCode);
        Assert.AreEqual("(37) Could not read Privacy Pass key file k.pem", failure.Lines[0]);
    }

    [TestMethod]
    public async Task ComposeAsync_KeyFileThatIsNotA2048BitRsaKey_IsExitThirtySevenAndNeverEchoesTheText()
    {
        const string Secret = "NOT-A-KEY-secret";

        var (_, failure) = await StartAndReadStatusAsync(_ => PrivacyPassKeyBytes(Secret), "--privacy-pass-issuer", "--privacy-pass-key", "issuer.pem");

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, failure!.ExitCode);
        Assert.AreEqual("(37) Privacy Pass key file issuer.pem must hold one 2048-bit RSA private key as a PEM", failure.Lines[0]);
        Assert.DoesNotContain(Secret, failure.Lines[0]);
    }

    [TestMethod]
    public async Task ComposeAsync_TokenKeyFileThatIsNotAKey_IsExitThirtySeven()
    {
        var (_, failure) = await StartAndReadStatusAsync(_ => PrivacyPassKeyBytes("%%%"), "--privacy-pass-token-key", "k.pem", "--require-private-token", "/a");

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, failure!.ExitCode);
        Assert.AreEqual("(37) Privacy Pass token key file k.pem must hold one 2048-bit RSA public key as a PEM or as base64url", failure.Lines[0]);
    }

    private static SurlCommandLineForKeys KeyLine(string option, string path) =>
        new(StartTestSeams.Parse(option is "--privacy-pass-key" ? ["--privacy-pass-issuer", option, path, "http://127.0.0.1:0/"] : [option, path, "--require-private-token", "/a", "http://127.0.0.1:0/"]));

    private sealed record SurlCommandLineForKeys(Surl.Cli.SurlCommandLine CommandLine);

    [TestMethod]
    public void ReadKeys_PrivateKeys_AreReadFromPkcs8AndPkcs1AndRefusedOtherwise()
    {
        using var rsa = RSA.Create(2048);
        using var small = RSA.Create(1024);
        using var curve = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var line = KeyLine("--privacy-pass-key", "k").CommandLine;

        Assert.IsNotNull(PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(rsa.ExportPkcs8PrivateKeyPem())).Keys!.IssuerKey);
        Assert.IsNotNull(PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(rsa.ExportRSAPrivateKeyPem())).Keys!.IssuerKey);
        Assert.IsNull(PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(small.ExportPkcs8PrivateKeyPem())).Keys);
        Assert.IsNull(PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(curve.ExportPkcs8PrivateKeyPem())).Keys);
        Assert.IsNull(PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(rsa.ExportSubjectPublicKeyInfoPem())).Keys);
        Assert.IsNull(PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(PemWithExponentThree())).Keys);
    }

    [TestMethod]
    public void ReadKeys_NoOption_ReadsNothing()
    {
        var line = StartTestSeams.Parse("http://127.0.0.1:0/");

        var (keys, exitCode, message) = PrivacyPassComposition.ReadKeys(line, _ => throw new InvalidOperationException("no file is read"));

        Assert.IsNull(keys);
        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(message);
    }

    [TestMethod]
    public void ReadKeys_TokenKeys_AreReadAsPemOrBase64UrlAndRefusedOtherwise()
    {
        using var rsa = RSA.Create(2048);
        using var small = RSA.Create(1024);
        using var curve = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var plain = rsa.ExportSubjectPublicKeyInfoPem();
        var tokenKey = TokenKey.FromPublicKey(new BlindRsaPublicKey(ToInteger(rsa.ExportParameters(false).Modulus!), 65537));
        var line = KeyLine("--privacy-pass-token-key", "k").CommandLine;
        var pssPem = PemEncoding.WriteString("PUBLIC KEY", tokenKey.Encode());

        foreach (var good in new[] { plain, pssPem, tokenKey.EncodeBase64Url(), tokenKey.EncodeBase64Url().TrimEnd('='), "\n" + tokenKey.EncodeBase64Url() + "\n" })
        {
            var read = PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(good)).Keys!.TokenKey!;
            CollectionAssert.AreEqual(tokenKey.Encode(), read.Encode(), good);
        }

        foreach (var bad in new[] { small.ExportSubjectPublicKeyInfoPem(), curve.ExportSubjectPublicKeyInfoPem(), rsa.ExportPkcs8PrivateKeyPem(), "AAAA", "%%%", string.Empty })
        {
            Assert.IsNull(PrivacyPassComposition.ReadKeys(line, _ => PrivacyPassKeyBytes(bad)).Keys, bad);
        }
    }

    [TestMethod]
    public void Compose_WithNothingAsked_MakesNeitherAndWithOnlyTheOriginMakesNoIssuer()
    {
        var none = PrivacyPassComposition.Compose(StartTestSeams.Parse("http://127.0.0.1:0/"), keys: null);
        Assert.IsNull(none.Issuer);
        Assert.IsNull(none.Origin);
        Assert.IsNull(PrivacyPassComposition.FormatKeyIdLine(none.Issuer, keys: null));

        using var rsa = RSA.Create(2048);
        var tokenKey = TokenKey.FromPublicKey(new BlindRsaPublicKey(ToInteger(rsa.ExportParameters(false).Modulus!), 65537));
        var originOnly = PrivacyPassComposition.Compose(
            StartTestSeams.Parse("--privacy-pass-token-key", "k", "--privacy-pass-issuer-name", "i.example", "--require-private-token", "/a", "http://127.0.0.1:0/"),
            new PrivacyPassStartKeys(null, tokenKey));
        Assert.IsNull(originOnly.Issuer);
        Assert.AreSame(tokenKey, originOnly.Origin!.TokenKey);
        Assert.AreEqual("i.example", originOnly.Origin.IssuerName);
    }

    [TestMethod]
    public void Compose_IssuerAndOrigin_ShareTheIssuersKey()
    {
        var made = PrivacyPassComposition.Compose(
            StartTestSeams.Parse("--privacy-pass-issuer", "--require-private-token", "/a", "http://127.0.0.1:0/"), keys: null);

        Assert.AreSame(made.Issuer!.Issuer!.TokenKey, made.Origin!.TokenKey);
        Assert.IsNull(made.Origin.IssuerName);
        StringAssert.StartsWith(PrivacyPassComposition.FormatKeyIdLine(made.Issuer, keys: null)!, "privacy pass issuer key id ");
    }

    [TestMethod]
    public void WriteLooseningWarning_WithoutASeed_WritesNothing()
    {
        var log = new StringWriter();

        PrivacyPassComposition.WriteLooseningWarning(StartTestSeams.Parse("http://127.0.0.1:0/"), log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    // A 2048-bit RSA key whose public exponent is 3: made from a generated key's primes when 3 is coprime to both p - 1 and q - 1.
    private static string PemWithExponentThree()
    {
        while (true)
        {
            using var generated = RSA.Create(2048);
            var original = generated.ExportParameters(includePrivateParameters: true);
            BigInteger primeP = ToInteger(original.P!);
            BigInteger primeQ = ToInteger(original.Q!);
            if ((primeP - 1) % 3 == 0 || (primeQ - 1) % 3 == 0)
            {
                continue;
            }

            var totient = (primeP - 1) * (primeQ - 1);
            // d is 3's inverse modulo the totient: (t + 1) / 3 when t is 2 modulo 3, (2t + 1) / 3 when it is 1.
            // OpenSSL checks d * e = 1 when the key is imported; Windows does not, so a wrong d broke only Linux and macOS.
            var exponent = totient % 3 == 2 ? (totient + 1) / 3 : ((2 * totient) + 1) / 3;
            var parameters = new RSAParameters
            {
                Modulus = original.Modulus,
                Exponent = [3],
                D = Pad(exponent, original.Modulus!.Length),
                P = original.P,
                Q = original.Q,
                DP = Pad(exponent % (primeP - 1), original.P!.Length),
                DQ = Pad(exponent % (primeQ - 1), original.Q!.Length),
                InverseQ = original.InverseQ,
            };
            using var odd = RSA.Create();
            odd.ImportParameters(parameters);

            return odd.ExportPkcs8PrivateKeyPem();
        }
    }

    private static byte[] Pad(BigInteger value, int length)
    {
        var bytes = value.ToByteArray(isUnsigned: true, isBigEndian: true);

        return [.. new byte[length - bytes.Length], .. bytes];
    }
}
