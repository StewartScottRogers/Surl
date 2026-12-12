using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Surl.Composition.Stores;
using Surl.Core;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// The <c>privacy_pass</c> store (ADR-0224 decision 6 item 1, BL-2810): <c>read_key</c>, <c>list_spent</c>, <c>forget_spent</c>, <c>mint_token</c> and
/// <c>clear</c>, and a reset that empties the spent set while a snapshot keeps it and a restore brings it back, none touching the key.
/// </summary>
[TestClass]
public sealed class PrivacyPassStoreCompositionTests
{
    private const string IssuerName = "issuer.example";

    private const string Host = "x";

    private static readonly Lazy<string> KeyPem = new(() =>
    {
        using var rsa = RSA.Create(2048);

        return rsa.ExportPkcs8PrivateKeyPem();
    });

    public TestContext TestContext { get; set; } = null!;

    private static PrivacyPassComposed Compose(string pem, params string[] options)
    {
        var line = StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]);
        var keys = PrivacyPassComposition.ReadKeys(line, _ => Encoding.UTF8.GetBytes(pem)).Keys;

        return PrivacyPassComposition.Compose(line, keys);
    }

    private static PrivacyPassComposed IssuerAndOrigin() =>
        Compose(KeyPem.Value, "--privacy-pass-issuer", "--privacy-pass-key", "k.pem", "--privacy-pass-issuer-name", IssuerName, "--require-private-token", "/hello.txt");

    private static DelegateStoreAdapter StoreOf(PrivacyPassComposed composed, RecordingSurlEventPublisher events, long? seed = null) =>
        PrivacyPassComposition.ComposeStore(composed, seed, events)!;

    private async Task<JsonElement> RunAsync(ISurlStore store, string operation, params (string Name, string Value)[] given)
    {
        var chosen = store.Operations.Single(candidate => candidate.Name == operation);
        var values = StoreArgumentValues.Check(chosen, given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text(pair.Value)));
        using var stream = new MemoryStream();
        await using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            await chosen.RunAsync(values, new JsonStoreResultWriter(json), TestContext.CancellationToken);
            json.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());

        return document.RootElement.Clone();
    }

    private static byte[] Nonce(byte first)
    {
        var nonce = new byte[32];
        nonce[0] = first;

        return nonce;
    }

    private static Token TokenIn(JsonElement minted)
    {
        Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(minted.GetProperty("authorization").GetString()!, out var bytes));
        Assert.IsTrue(Token.TryParse(bytes, out var token));

        return token!;
    }

    [TestMethod]
    public void ComposeStore_NeitherIssuerNorOrigin_HoldsNoStore()
    {
        var none = PrivacyPassComposition.Compose(StartTestSeams.Parse("http://127.0.0.1:0/"), keys: null);

        Assert.IsNull(PrivacyPassComposition.ComposeStore(none, seed: null, new RecordingSurlEventPublisher()));
    }

    [TestMethod]
    public void ComposeStore_AnIssuerAndAnOrigin_IsNamedPrivacyPassAndHoldsTheOriginsSpentSet()
    {
        var composed = IssuerAndOrigin();

        var store = StoreOf(composed, new RecordingSurlEventPublisher());

        Assert.AreEqual(new StoreName("privacy_pass"), store.Name);
        Assert.AreSame(composed.Origin!.SpentTokens, ((ISurlStore)store).Instance);
        CollectionAssert.AreEqual(
            new[] { "read_key", "list_spent", "forget_spent", "mint_token", "clear" },
            store.Operations.Select(operation => operation.Name).ToArray());
    }

    [TestMethod]
    public async Task ReadKey_AnIssuerAndOrigin_ReadsTheTypeTheKeyIdAndTheTokenKeyAndNothingPrivate()
    {
        var composed = IssuerAndOrigin();
        var tokenKey = composed.Issuer!.Issuer!.TokenKey;

        var result = await RunAsync(StoreOf(composed, new RecordingSurlEventPublisher()), "read_key");

        Assert.AreEqual(2, result.GetProperty("token_type").GetInt32());
        Assert.AreEqual(Convert.ToHexString(tokenKey.KeyId), result.GetProperty("key_id").GetString());
        Assert.AreEqual(tokenKey.EncodeBase64Url(), result.GetProperty("token_key").GetString());
        Assert.AreEqual(3, result.EnumerateObject().Count());
    }

    [TestMethod]
    public async Task ReadKey_AnIssuerWithNoOrigin_ReadsTheIssuersKey()
    {
        var composed = Compose(KeyPem.Value, "--privacy-pass-issuer", "--privacy-pass-key", "k.pem");

        var result = await RunAsync(StoreOf(composed, new RecordingSurlEventPublisher()), "read_key");

        Assert.AreEqual(Convert.ToHexString(composed.Issuer!.Issuer!.TokenKey.KeyId), result.GetProperty("key_id").GetString());
    }

    [TestMethod]
    public async Task ReadKey_AnOriginOverATokenKeyFile_ReadsThatKey()
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(KeyPem.Value);
        var composed = Compose(rsa.ExportSubjectPublicKeyInfoPem(), "--privacy-pass-token-key", "k.pem", "--require-private-token", "/a");

        var result = await RunAsync(StoreOf(composed, new RecordingSurlEventPublisher()), "read_key");

        Assert.AreEqual(composed.Origin!.TokenKey!.EncodeBase64Url(), result.GetProperty("token_key").GetString());
    }

    [TestMethod]
    public async Task ListSpent_TwoSpentNonces_ListsThemOldestFirstWithTheCount()
    {
        var composed = IssuerAndOrigin();
        var store = StoreOf(composed, new RecordingSurlEventPublisher());
        var empty = await RunAsync(store, "list_spent");
        composed.Origin!.SpentTokens.Spend(Nonce(2));
        composed.Origin.SpentTokens.Spend(Nonce(1));

        var listed = await RunAsync(store, "list_spent");

        Assert.AreEqual(0, empty.GetProperty("count").GetInt32());
        Assert.AreEqual(0, empty.GetProperty("spent").GetArrayLength());
        Assert.AreEqual(2, listed.GetProperty("count").GetInt32());
        CollectionAssert.AreEqual(
            new[] { Convert.ToHexString(Nonce(2)), Convert.ToHexString(Nonce(1)) },
            listed.GetProperty("spent").EnumerateArray().Select(item => item.GetProperty("nonce").GetString()).ToArray());
    }

    [TestMethod]
    public async Task ForgetSpent_ASpentNonce_LetsItBeSpentAgainAndPublishesDeleted()
    {
        var composed = IssuerAndOrigin();
        var events = new RecordingSurlEventPublisher();
        var store = StoreOf(composed, events);
        composed.Origin!.SpentTokens.Spend(Nonce(7));
        composed.Origin.SpentTokens.Spend(Nonce(8));

        await RunAsync(store, "forget_spent", ("nonce", Convert.ToHexString(Nonce(7)).ToLowerInvariant()));

        Assert.AreEqual(PrivacyPassSpendOutcome.Spent, composed.Origin.SpentTokens.Spend(Nonce(7)));
        var change = (StoreChangedEvent)Assert.ContainsSingle(events.Events);
        Assert.AreEqual(new StoreName("privacy_pass"), change.Store);
        Assert.AreEqual((StoreChangeName)StoreChange.Deleted, change.Change);
        Assert.AreEqual("spent/1", change.Name);
    }

    [TestMethod]
    public async Task ForgetSpent_ANonceThatIsNotSpentOrNotANonce_IsRefusedAndPublishesNothing()
    {
        var events = new RecordingSurlEventPublisher();
        var store = StoreOf(IssuerAndOrigin(), events);

        var unknown = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "forget_spent", ("nonce", Convert.ToHexString(Nonce(1)))));
        var tooShort = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "forget_spent", ("nonce", "ABCD")));
        var notHex = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "forget_spent", ("nonce", new string('Z', 64))));

        Assert.AreEqual("That nonce is not spent.", unknown.Message);
        Assert.AreEqual("nonce must be 64 hexadecimal digits.", tooShort.Message);
        Assert.AreEqual("nonce must be 64 hexadecimal digits.", notHex.Message);
        Assert.IsEmpty(events.Events);
    }

    [TestMethod]
    public async Task Clear_ASpentSet_EmptiesItAndPublishesReset()
    {
        var composed = IssuerAndOrigin();
        var events = new RecordingSurlEventPublisher();
        composed.Origin!.SpentTokens.Spend(Nonce(1));

        await RunAsync(StoreOf(composed, events), "clear");

        Assert.AreEqual(0, composed.Origin.SpentTokens.Count);
        Assert.AreEqual((StoreChangeName)StoreChange.Reset, ((StoreChangedEvent)Assert.ContainsSingle(events.Events)).Change);
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_TheSpentSet_ResetEmptiesItSnapshotKeepsItAndRestoreBringsItBackWithTheKeyUntouched()
    {
        var composed = IssuerAndOrigin();
        var events = new RecordingSurlEventPublisher();
        var store = StoreOf(composed, events);
        var spent = composed.Origin!.SpentTokens;
        spent.Spend(Nonce(1));
        spent.Spend(Nonce(2));
        var keyBefore = (await RunAsync(store, "read_key")).GetRawText();

        var snapshot = await store.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken);
        spent.Spend(Nonce(3));
        await store.ResetAsync(TestContext.CancellationToken);
        var afterReset = spent.Count;
        await snapshot.RestoreAsync(TestContext.CancellationToken);

        Assert.AreEqual(128, snapshot.ByteCount);
        Assert.AreEqual(0, afterReset);
        CollectionAssert.AreEqual(new[] { Convert.ToHexString(Nonce(1)), Convert.ToHexString(Nonce(2)) }, spent.Nonces().ToArray());
        Assert.AreEqual(keyBefore, (await RunAsync(store, "read_key")).GetRawText());
        CollectionAssert.AreEqual(
            new[] { (StoreChangeName)StoreChange.Reset, StoreChange.Restored },
            events.Events.Cast<StoreChangedEvent>().Select(change => change.Change).ToArray());
    }

    [TestMethod]
    public async Task MintToken_ForAChosenPath_ReturnsAnAuthorizationTheOriginAcceptsOnce()
    {
        var composed = IssuerAndOrigin();
        var store = StoreOf(composed, new RecordingSurlEventPublisher());
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(IssuerName, "/hello.txt", Host, out var challenge));

        var minted = await RunAsync(store, "mint_token", ("path", "/hello.txt"), ("host", Host));

        var token = TokenIn(minted);
        var checker = new PrivacyPassTokenChecker([composed.Origin!.TokenKey!]);
        Assert.AreEqual(TokenCheckResult.Accepted, checker.Check(token.Encode(), challenge!));
        Assert.AreEqual(0, composed.Origin.SpentTokens.Count, "minting itself spends nothing");
        Assert.AreEqual(PrivacyPassSpendOutcome.Spent, composed.Origin.SpentTokens.Spend(token.Nonce));
        Assert.AreEqual(PrivacyPassSpendOutcome.AlreadySpent, composed.Origin.SpentTokens.Spend(token.Nonce));

    }

    [TestMethod]
    public async Task MintToken_WithAGivenNonce_CarriesThatNonceAndForgetSpentLetsItBeSpentAgain()
    {
        var composed = IssuerAndOrigin();
        var store = StoreOf(composed, new RecordingSurlEventPublisher());
        var nonce = Convert.ToHexString(Nonce(9));

        var token = TokenIn(await RunAsync(store, "mint_token", ("path", "/hello.txt"), ("host", Host), ("nonce", nonce.ToLowerInvariant())));

        Assert.AreEqual(nonce, Convert.ToHexString(token.Nonce));
        composed.Origin!.SpentTokens.Spend(token.Nonce);
        await RunAsync(store, "forget_spent", ("nonce", nonce));
        Assert.AreEqual(PrivacyPassSpendOutcome.Spent, composed.Origin.SpentTokens.Spend(token.Nonce));
    }

    [TestMethod]
    public async Task MintToken_TwiceWithoutASeed_MakesTwoDifferentNonces()
    {
        var store = StoreOf(IssuerAndOrigin(), new RecordingSurlEventPublisher());

        var first = TokenIn(await RunAsync(store, "mint_token", ("path", "/hello.txt"), ("host", Host)));
        var second = TokenIn(await RunAsync(store, "mint_token", ("path", "/hello.txt"), ("host", Host)));

        Assert.AreNotEqual(Convert.ToHexString(first.Nonce), Convert.ToHexString(second.Nonce));
    }

    [TestMethod]
    public async Task MintToken_UnderTheSameSeed_RepeatsTheSameTokensInOrder()
    {
        var composed = IssuerAndOrigin();
        var one = StoreOf(composed, new RecordingSurlEventPublisher(), seed: 5);
        var two = StoreOf(composed, new RecordingSurlEventPublisher(), seed: 5);
        var other = StoreOf(composed, new RecordingSurlEventPublisher(), seed: 6);

        var firstOfOne = (await RunAsync(one, "mint_token", ("path", "/hello.txt"), ("host", Host))).GetRawText();
        var secondOfOne = (await RunAsync(one, "mint_token", ("path", "/hello.txt"), ("host", Host))).GetRawText();
        var firstOfTwo = (await RunAsync(two, "mint_token", ("path", "/hello.txt"), ("host", Host))).GetRawText();
        var firstOfOther = (await RunAsync(other, "mint_token", ("path", "/hello.txt"), ("host", Host))).GetRawText();

        Assert.AreEqual(firstOfOne, firstOfTwo);
        Assert.AreNotEqual(firstOfOne, secondOfOne);
        Assert.AreNotEqual(firstOfOne, firstOfOther);
    }

    [TestMethod]
    public async Task MintToken_ForAnIssuerWithNoIssuerNameOrOrigin_NamesTheHostAsIssuer()
    {
        var composed = Compose(KeyPem.Value, "--privacy-pass-issuer", "--privacy-pass-key", "k.pem");
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(Host, "/any", Host, out var challenge));

        var token = TokenIn(await RunAsync(StoreOf(composed, new RecordingSurlEventPublisher()), "mint_token", ("path", "/any"), ("host", Host)));

        Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([composed.Issuer!.Issuer!.TokenKey]).Check(token.Encode(), challenge!));
    }

    [TestMethod]
    public async Task MintToken_OnAnOriginThatIsNotAnIssuer_IsRefusedWithoutAKey()
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(KeyPem.Value);
        var composed = Compose(rsa.ExportSubjectPublicKeyInfoPem(), "--privacy-pass-token-key", "k.pem", "--require-private-token", "/a");

        var refused = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(StoreOf(composed, new RecordingSurlEventPublisher()), "mint_token", ("path", "/a"), ("host", Host)));

        Assert.AreEqual("This instance is not a Privacy Pass issuer, so it holds no key to sign with.", refused.Message);
    }

    [TestMethod]
    public async Task MintToken_ABadPathHostOrNonce_IsRefusedWithAFixedReason()
    {
        var store = StoreOf(IssuerAndOrigin(), new RecordingSurlEventPublisher());

        var relative = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "mint_token", ("path", "hello.txt"), ("host", Host)));
        var withQuery = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "mint_token", ("path", "/a?b=1"), ("host", Host)));
        var badHost = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "mint_token", ("path", "/a"), ("host", "a/b")));
        var badNonce = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(store, "mint_token", ("path", "/a"), ("host", Host), ("nonce", "00")));

        Assert.AreEqual("path must be an absolute path with no query or fragment.", relative.Message);
        Assert.AreEqual(relative.Message, withQuery.Message);
        Assert.AreEqual("host must be a server name, with an optional port.", badHost.Message);
        Assert.AreEqual("nonce must be 64 hexadecimal digits.", badNonce.Message);
    }

    [TestMethod]
    public async Task ComposeAsync_WithAnIssuerAndAnOrigin_HoldsThePrivacyPassStoreAndAMintedTokenIsAcceptedOnceOverHttp()
    {
        var pem = KeyPem.Value;
        var connection = new TaskCompletionSource<FakeConnection>();
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = connection.Task },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--privacy-pass-issuer", "--privacy-pass-key", "k.pem", "--privacy-pass-issuer-name", IssuerName, "--require-private-token", "/hello.txt", "http://127.0.0.1:0/"),
            seams.Seams with { ReadStartFile = _ => Encoding.UTF8.GetBytes(pem) },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var minted = await RunThroughTheFacadeAsync(serving, "mint_token", ("path", "/hello.txt"), ("host", Host));
        var authorization = minted.GetProperty("authorization").GetString()!;
        var request = $"GET /hello.txt HTTP/1.1\r\nHost: {Host}\r\nAuthorization: {authorization}\r\n\r\n"
            + $"GET /hello.txt HTTP/1.1\r\nHost: {Host}\r\nAuthorization: {authorization}\r\nConnection: close\r\n\r\n";
        var fake = new FakeConnection(Encoding.ASCII.GetBytes(request));
        connection.SetResult(fake);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await fake.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        var listedAfterTheFirst = await RunThroughTheFacadeAsync(serving, "list_spent");
        await stop.CancelAsync();
        await serve;

        var replies = Encoding.ASCII.GetString(fake.WrittenBytes).Split("HTTP/1.1 ", StringSplitOptions.RemoveEmptyEntries);
        StringAssert.StartsWith(replies[0], "404 ");
        StringAssert.StartsWith(replies[1], "401 ");
        Assert.AreEqual(1, listedAfterTheFirst.GetProperty("count").GetInt32());
        List<SurlEvent> events = [];
        while (subscription.TryRead(out var surlEvent))
        {
            events.Add(surlEvent!);
        }

        var privacyPass = events.OfType<PrivacyPassEvent>().ToArray();
        CollectionAssert.AreEqual(
            new[] { (PrivacyPassAction.TokenAccepted, string.Empty), (PrivacyPassAction.TokenRefused, "already-spent") },
            privacyPass.Select(published => (published.Action, published.Reason)).ToArray());
        Assert.IsTrue(events.OfType<StoreChangedEvent>().Any(change => change.Store == new StoreName("privacy_pass") && change.Name == "spent/1"));
    }

    private async Task<JsonElement> RunThroughTheFacadeAsync(ComposedServing serving, string operation, params (string Name, string Value)[] given)
    {
        using var stream = new MemoryStream();
        await using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            await serving.Stores.RunOperationAsync(
                new StoreName("privacy_pass"),
                operation,
                given.ToDictionary(pair => pair.Name, pair => StoreArgumentValue.Text(pair.Value)),
                new JsonStoreResultWriter(json),
                TestContext.CancellationToken);
            json.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());

        return document.RootElement.Clone();
    }

    [TestMethod]
    public async Task ComposeAsync_WithoutThePrivacyPassOptions_HoldsNoPrivacyPassStore()
    {
        var seams = new StartTestSeams();
        var start = await SurlServerComposition.ComposeAsync(StartTestSeams.Parse("http://127.0.0.1:0/"), seams.Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;

        await Assert.ThrowsExactlyAsync<StoreNotFoundException>(() => RunThroughTheFacadeAsync(serving, "read_key"));
    }
}
