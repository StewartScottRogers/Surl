using System.Text;
using System.Text.Json;
using Surl.Composition.Stores;
using Surl.Core;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// Token type 1 (private verification, RFC 9578 section 5) in the Privacy Pass composition and its <c>privacy_pass</c> store
/// (ADR-0224, BL-2812): the secret key file, the issuer and origin it makes, the key ID line, <c>read_key</c> and <c>mint_token</c>.
/// </summary>
[TestClass]
public sealed class PrivacyPassVoprfCompositionTests
{
    private const string Host = "x";

    private const string KeyFile = "voprf.txt";

    // A scalar of the P-384 group: 47 zero bytes and a 7.
    private static readonly string KeyHex = new string('0', 94) + "07";

    public TestContext TestContext { get; set; } = null!;

    private static (PrivacyPassStartKeys? Keys, SurlExitCode ExitCode, string? Message) Read(string content, params string[] options) =>
        PrivacyPassComposition.ReadKeys(
            StartTestSeams.Parse([.. options, "--privacy-pass-voprf-key", KeyFile, "http://127.0.0.1:0/"]),
            path => path == KeyFile ? Encoding.UTF8.GetBytes(content) : throw new FileNotFoundException(path));

    private static (PrivacyPassComposed Composed, PrivacyPassStartKeys? Keys) Compose(params string[] options)
    {
        var line = StartTestSeams.Parse([.. options, "http://127.0.0.1:0/"]);
        var keys = PrivacyPassComposition.ReadKeys(
            line,
            path => path == KeyFile ? Encoding.UTF8.GetBytes(KeyHex) : throw new FileNotFoundException(path)).Keys;

        return (PrivacyPassComposition.Compose(line, keys), keys);
    }

    private async Task<JsonElement> RunAsync(ISurlStore store, string operation, params (string Name, StoreArgumentValue Value)[] given)
    {
        var chosen = store.Operations.Single(candidate => candidate.Name == operation);
        var values = StoreArgumentValues.Check(chosen, given.ToDictionary(pair => pair.Name, pair => pair.Value));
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

    private static (string Name, StoreArgumentValue Value) Text(string name, string value) => (name, StoreArgumentValue.Text(value));

    private static DelegateStoreAdapter StoreOf(PrivacyPassComposed composed, long? seed = null) =>
        PrivacyPassComposition.ComposeStore(composed, seed, new RecordingSurlEventPublisher())!;

    [TestMethod]
    public void ReadKeys_AValidKeyFile_GivesTheKeyAndTrimsWhitespace()
    {
        var (keys, exitCode, message) = Read(KeyHex + "\r\n", "--privacy-pass-issuer", "--privacy-pass-type", "1");

        Assert.IsNotNull(keys!.VoprfKey);
        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(message);
    }

    [TestMethod]
    public void ReadKeys_ABadKeyFile_IsRefusedByNamingTheFileAndNeverItsContent()
    {
        var secretLooking = new string('0', 96);
        foreach (var content in new[] { "zz", KeyHex + "00", new string('g', 96), secretLooking })
        {
            var (keys, exitCode, message) = Read(content, "--privacy-pass-issuer", "--privacy-pass-type", "1");

            Assert.IsNull(keys);
            Assert.AreEqual(SurlExitCode.CouldNotReadFile, exitCode);
            StringAssert.Contains(message!, KeyFile);
            Assert.DoesNotContain(content, message!, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void ReadKeys_AnUnreadableKeyFile_IsRefused()
    {
        var line = StartTestSeams.Parse("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-voprf-key", KeyFile, "http://127.0.0.1:0/");

        var (keys, exitCode, message) = PrivacyPassComposition.ReadKeys(line, path => throw new FileNotFoundException(path));

        Assert.IsNull(keys);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, exitCode);
        StringAssert.Contains(message!, KeyFile);
    }

    [TestMethod]
    public void Compose_TypeOneOnly_HasNoBlindRsaIssuerAndAVoprfOne()
    {
        var (composed, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--require-private-token", "/a");

        Assert.IsNull(composed.Issuer!.Issuer);
        Assert.IsNotNull(composed.Issuer.VoprfIssuer);
        Assert.IsNull(composed.Origin!.TokenKey);
        Assert.IsNotNull(composed.Origin.VoprfKey);
    }

    [TestMethod]
    public void Compose_BothTypes_HasBothIssuersAndTheOriginTrustsBoth()
    {
        var (composed, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "2", "--privacy-pass-type", "1", "--require-private-token", "/a");

        Assert.IsNotNull(composed.Issuer!.Issuer);
        Assert.IsNotNull(composed.Issuer.VoprfIssuer);
        Assert.IsNotNull(composed.Origin!.TokenKey);
        Assert.IsNotNull(composed.Origin.VoprfKey);
    }

    [TestMethod]
    public void Compose_NoTypeOption_IsTypeTwoOnlyAsBefore()
    {
        var (composed, _) = Compose("--privacy-pass-issuer", "--require-private-token", "/a");

        Assert.IsNotNull(composed.Issuer!.Issuer);
        Assert.IsNull(composed.Issuer.VoprfIssuer);
        Assert.IsNull(composed.Origin!.VoprfKey);
    }

    [TestMethod]
    public void Compose_TheSameSeed_GivesTheSameTypeOneKeyAndADifferentSeedAnother()
    {
        var one = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-seed", "4").Composed.Issuer!.VoprfIssuer!.TokenKey;
        var again = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-seed", "4").Composed.Issuer!.VoprfIssuer!.TokenKey;
        var other = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-seed", "5").Composed.Issuer!.VoprfIssuer!.TokenKey;
        var random = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1").Composed.Issuer!.VoprfIssuer!.TokenKey;

        CollectionAssert.AreEqual(one.EncodedKey.ToArray(), again.EncodedKey.ToArray());
        CollectionAssert.AreNotEqual(one.EncodedKey.ToArray(), other.EncodedKey.ToArray());
        CollectionAssert.AreNotEqual(one.EncodedKey.ToArray(), random.EncodedKey.ToArray());
    }

    [TestMethod]
    public void FormatVoprfKeyIdLine_ForAKeyMadeAtStart_NamesTheKeyIdAndOtherwiseIsNull()
    {
        var (made, madeKeys) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1");
        var (fromFile, fileKeys) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-voprf-key", KeyFile);
        var (typeTwo, _) = Compose("--privacy-pass-issuer");

        var line = PrivacyPassComposition.FormatVoprfKeyIdLine(made.Issuer, madeKeys)!;

        Assert.AreEqual("privacy pass issuer type 1 key id " + Convert.ToHexString(made.Issuer!.VoprfIssuer!.TokenKey.KeyId), line);
        Assert.IsNull(PrivacyPassComposition.FormatVoprfKeyIdLine(fromFile.Issuer, fileKeys));
        Assert.IsNull(PrivacyPassComposition.FormatVoprfKeyIdLine(typeTwo.Issuer, keys: null));
        Assert.IsNull(PrivacyPassComposition.FormatVoprfKeyIdLine(issuer: null, keys: null));
        Assert.IsNull(PrivacyPassComposition.FormatKeyIdLine(made.Issuer, madeKeys), "a type 1 only issuer has no type 2 key ID");
    }

    [TestMethod]
    public async Task ReadKey_TypeOneOnly_ReadsTheVoprfKeyOnly()
    {
        var (composed, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--require-private-token", "/a");

        var result = await RunAsync(StoreOf(composed), "read_key");

        var key = composed.Origin!.VoprfKey!;
        Assert.AreEqual(1, result.GetProperty("voprf_token_type").GetInt32());
        Assert.AreEqual(Convert.ToHexString(key.KeyId), result.GetProperty("voprf_key_id").GetString());
        Assert.AreEqual(key.EncodeBase64Url(), result.GetProperty("voprf_token_key").GetString());
        Assert.IsFalse(result.TryGetProperty("token_type", out _));
    }

    [TestMethod]
    public async Task ReadKey_IssuersWithNoOrigin_ReadTheKeysOfTheTypesTheyServe()
    {
        var (typeOne, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1");
        var (typeTwo, _) = Compose("--privacy-pass-issuer");
        var (both, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-type", "2");

        var one = await RunAsync(StoreOf(typeOne), "read_key");
        var two = await RunAsync(StoreOf(typeTwo), "read_key");
        var bothRead = await RunAsync(StoreOf(both), "read_key");

        Assert.IsTrue(one.TryGetProperty("voprf_key_id", out _));
        Assert.IsFalse(one.TryGetProperty("key_id", out _));
        Assert.IsTrue(two.TryGetProperty("key_id", out _));
        Assert.IsFalse(two.TryGetProperty("voprf_key_id", out _));
        Assert.IsTrue(bothRead.TryGetProperty("key_id", out _));
        Assert.IsTrue(bothRead.TryGetProperty("voprf_key_id", out _));
    }

    [TestMethod]
    public async Task ReadKey_AnOriginOverAnIssuerElsewhere_ReadsTheTypeTwoKeyOnly()
    {
        var line = StartTestSeams.Parse("--privacy-pass-token-key", "k.pem", "--require-private-token", "/a", "http://127.0.0.1:0/");
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var keys = PrivacyPassComposition.ReadKeys(line, _ => Encoding.UTF8.GetBytes(rsa.ExportSubjectPublicKeyInfoPem())).Keys;

        var result = await RunAsync(StoreOf(PrivacyPassComposition.Compose(line, keys)), "read_key");

        Assert.IsTrue(result.TryGetProperty("key_id", out _));
        Assert.IsFalse(result.TryGetProperty("voprf_key_id", out _));
    }

    [TestMethod]
    public async Task ReadKey_BothTypes_ReadsBoth()
    {
        var (composed, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "2", "--privacy-pass-type", "1", "--require-private-token", "/a");

        var result = await RunAsync(StoreOf(composed), "read_key");

        Assert.AreEqual(2, result.GetProperty("token_type").GetInt32());
        Assert.AreEqual(1, result.GetProperty("voprf_token_type").GetInt32());
    }

    [TestMethod]
    public async Task MintToken_TypeOne_GivesATokenTheKeyAccepts()
    {
        var (composed, keys) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-voprf-key", KeyFile, "--privacy-pass-issuer-name", "issuer.example", "--require-private-token", "/a");
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(1, "issuer.example", "/a", Host, out var challenge));

        var minted = await RunAsync(StoreOf(composed), "mint_token", Text("path", "/a"), Text("host", Host));

        Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(minted.GetProperty("authorization").GetString()!, out var bytes));
        Assert.AreEqual(VoprfTokenFormat.TokenLength, bytes.Length);
        Assert.AreEqual(TokenCheckResult.Accepted, new VoprfTokenChecker(keys!.VoprfKey!).Check(bytes, challenge!));
    }

    [TestMethod]
    public async Task MintToken_TypeOneAskedForOnABothIssuer_AndTypeTwoByDefault()
    {
        var (composed, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-type", "2");
        var store = StoreOf(composed);

        var one = await RunAsync(store, "mint_token", Text("path", "/a"), Text("host", Host), ("type", StoreArgumentValue.Integer(1)));
        var defaulted = await RunAsync(store, "mint_token", Text("path", "/a"), Text("host", Host));

        Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(one.GetProperty("authorization").GetString()!, out var oneBytes));
        Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(defaulted.GetProperty("authorization").GetString()!, out var defaultedBytes));
        Assert.AreEqual(VoprfTokenFormat.TokenLength, oneBytes.Length);
        Assert.AreNotEqual(VoprfTokenFormat.TokenLength, defaultedBytes.Length);
    }

    [TestMethod]
    public async Task MintToken_TypeOneOnlyIssuerWithNoTypeGiven_MintsTypeOne()
    {
        var (composed, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1");

        var minted = await RunAsync(StoreOf(composed), "mint_token", Text("path", "/a"), Text("host", Host));

        Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(minted.GetProperty("authorization").GetString()!, out var bytes));
        Assert.AreEqual(VoprfTokenFormat.TokenLength, bytes.Length);
    }

    [TestMethod]
    public async Task MintToken_ATypeTheIssuerDoesNotServeOrNoTypeAtAll_IsRefused()
    {
        var (typeOne, _) = Compose("--privacy-pass-issuer", "--privacy-pass-type", "1");
        var (typeTwo, _) = Compose("--privacy-pass-issuer");

        var notServedTwo = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() =>
            RunAsync(StoreOf(typeOne), "mint_token", Text("path", "/a"), Text("host", Host), ("type", StoreArgumentValue.Integer(2))));
        var notServedOne = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() =>
            RunAsync(StoreOf(typeTwo), "mint_token", Text("path", "/a"), Text("host", Host), ("type", StoreArgumentValue.Integer(1))));
        var unknown = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() =>
            RunAsync(StoreOf(typeTwo), "mint_token", Text("path", "/a"), Text("host", Host), ("type", StoreArgumentValue.Integer(3))));

        StringAssert.Contains(notServedTwo.Message, "does not issue tokens of that type");
        StringAssert.Contains(notServedOne.Message, "does not issue tokens of that type");
        StringAssert.Contains(unknown.Message, "type must be 1 or 2");
    }
}
