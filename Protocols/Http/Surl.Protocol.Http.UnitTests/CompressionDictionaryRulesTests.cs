using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.HttpServing;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// Finding the dictionary a request's <c>Available-Dictionary</c> names (RFC 9842 sections 2.2, 2.2.2, 2.3 and 9.3.3;
/// ADR-0214 decisions 3 and 6). Every hash is the SHA-256 of the dictionary's bytes, computed here, sent as the RFC's
/// Structured Fields Byte Sequence.
/// </summary>
[TestClass]
public sealed class CompressionDictionaryRulesTests
{
    private static readonly byte[] DictionaryBytes = Encoding.ASCII.GetBytes("<html><head><title>Surl</title></head><body>common template</body></html>");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task FindAsync_HashAndPathFit_FindsTheDictionaryWithItsBytesAndHash()
    {
        var rules = Rules(Rule("/dict.bin", "/pages/*", null, "v1"));

        var lookup = await rules.FindAsync(Request("/pages/a.html?x=1", Hash(DictionaryBytes)), [], TestContext.CancellationToken);

        Assert.IsTrue(lookup.IsFound);
        Assert.AreEqual("/dict.bin", lookup.Rule!.Path);
        CollectionAssert.AreEqual(DictionaryBytes, lookup.Dictionary);
        CollectionAssert.AreEqual(SHA256.HashData(DictionaryBytes), lookup.Hash);
        Assert.IsNull(lookup.MissReason);
    }

    [TestMethod]
    public async Task FindAsync_WrongHash_ServesIdentityWithHashMismatch()
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));

        var lookup = await rules.FindAsync(Request("/a", ":" + Convert.ToBase64String(new byte[32]) + ":"), [], TestContext.CancellationToken);

        Assert.IsFalse(lookup.IsFound);
        Assert.AreEqual("hash-mismatch", lookup.MissReason);
    }

    [TestMethod]
    public async Task FindAsync_PathOutsideMatch_ServesIdentityWithNotMatching()
    {
        var rules = Rules(Rule("/dict.bin", "/pages/*", null, null));

        var lookup = await rules.FindAsync(Request("/other/a.html", Hash(DictionaryBytes)), [], TestContext.CancellationToken);

        Assert.IsFalse(lookup.IsFound);
        Assert.AreEqual("not-matching", lookup.MissReason);
    }

    [TestMethod]
    public async Task FindAsync_DictionaryFileGone_SaysDictionaryMissing()
    {
        var rules = Rules(Rule("/gone.bin", "/*", null, null));

        var lookup = await rules.FindAsync(Request("/a", Hash(DictionaryBytes)), [], TestContext.CancellationToken);

        Assert.AreEqual("dictionary-missing", lookup.MissReason);
    }

    [TestMethod]
    public async Task FindAsync_DictionaryPathNoStoreMapsToAFile_SaysDictionaryMissing()
    {
        var rules = Rules(Rule("/../outside.bin", "/*", null, null));

        var lookup = await rules.FindAsync(Request("/a", Hash(DictionaryBytes)), [], TestContext.CancellationToken);

        Assert.AreEqual("dictionary-missing", lookup.MissReason);
    }

    [TestMethod]
    public async Task FindAsync_DictionaryPastTheLimit_SaysTooLargeAndOneAtTheLimitIsUsed()
    {
        var atLimit = new byte[CompressionDictionaryRules.MaxDictionaryBytes];
        var fileSystem = FileSystem()
            .AddFile(Path.Join(Root, "limit.bin"), atLimit, FileTime)
            .AddFile(Path.Join(Root, "big.bin"), new byte[CompressionDictionaryRules.MaxDictionaryBytes + 1], FileTime);

        var tooLarge = await Rules(fileSystem, Rule("/big.bin", "/*", null, null)).FindAsync(Request("/a", Hash(atLimit)), [], TestContext.CancellationToken);
        var allowed = await Rules(fileSystem, Rule("/limit.bin", "/*", null, null)).FindAsync(Request("/a", Hash(atLimit)), [], TestContext.CancellationToken);

        Assert.AreEqual("too-large", tooLarge.MissReason);
        Assert.IsTrue(allowed.IsFound);
    }

    [TestMethod]
    public async Task FindAsync_TheFileIsReplaced_TheOldHashNoLongerFindsItAndTheNewOneDoes()
    {
        var fileSystem = FileSystem();
        var rules = Rules(fileSystem, Rule("/dict.bin", "/*", null, null));
        var replacement = Encoding.ASCII.GetBytes("a new dictionary");
        fileSystem.AddFile(Path.Join(Root, "dict.bin"), replacement, FileTime);

        var old = await rules.FindAsync(Request("/a", Hash(DictionaryBytes)), [], TestContext.CancellationToken);
        var current = await rules.FindAsync(Request("/a", Hash(replacement)), [], TestContext.CancellationToken);

        Assert.AreEqual("hash-mismatch", old.MissReason);
        Assert.IsTrue(current.IsFound);
    }

    [TestMethod]
    public async Task FindAsync_TwoDictionariesOneFits_FindsTheFittingOne()
    {
        var rules = Rules(Rule("/dict.bin", "/css/*", null, null), Rule("/dict.bin", "/pages/*", null, "second"));

        var lookup = await rules.FindAsync(Request("/pages/a", Hash(DictionaryBytes)), [], TestContext.CancellationToken);

        Assert.AreEqual("second", lookup.Rule!.Id);
    }

    [TestMethod]
    [DataRow(null, true)]
    [DataRow("document", true)]
    [DataRow("DOCUMENT", true)]
    [DataRow("image", false)]
    public async Task FindAsync_MatchDest_IsCheckedOnlyWhenTheRequestNamesADestination(string? destination, bool found)
    {
        var rules = Rules(Rule("/dict.bin", "/*", ["document"], null));
        var fields = destination is null ? Array.Empty<KeyValuePair<string, string>>() : [new("Sec-Fetch-Dest", destination)];

        var lookup = await rules.FindAsync(Request("/a", Hash(DictionaryBytes), fields), [], TestContext.CancellationToken);

        Assert.AreEqual(found, lookup.IsFound);
        Assert.AreEqual(found ? null : "not-matching", lookup.MissReason);
    }

    [TestMethod]
    public async Task FindAsync_NoMatchDestOnTheRule_FindsItForAnyDestination()
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));

        var lookup = await rules.FindAsync(Request("/a", Hash(DictionaryBytes), [new("Sec-Fetch-Dest", "image")]), [], TestContext.CancellationToken);

        Assert.IsTrue(lookup.IsFound);
    }

    [TestMethod]
    public async Task FindAsync_NoAvailableDictionaryField_AsksForNothing()
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));

        var lookup = await rules.FindAsync(new HttpRequest("GET", "/a", "127.0.0.1", [], new NoBody()), [], TestContext.CancellationToken);

        Assert.AreSame(CompressionDictionaryLookup.NotAsked, lookup);
        Assert.IsFalse(lookup.IsFound);
        Assert.IsNull(lookup.MissReason);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("::")]
    [DataRow(":AAAA:")]
    [DataRow("pZGm1Av0IEBKARczz7exkNYsZb8LzaMrV7J32a2fFG4=")]
    [DataRow(":pZGm1Av0IEBKARczz7exkNYsZb8LzaMrV7J32a2fFG4=")]
    [DataRow(":not base64 at all!:")]
    [DataRow("sha-256=:pZGm1Av0IEBKARczz7exkNYsZb8LzaMrV7J32a2fFG4=:")]
    public async Task FindAsync_MalformedAvailableDictionary_IsIgnoredNeverRefused(string value)
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));

        var lookup = await rules.FindAsync(Request("/a", value), [], TestContext.CancellationToken);

        Assert.AreSame(CompressionDictionaryLookup.NotAsked, lookup);
    }

    [TestMethod]
    public async Task FindAsync_TwoAvailableDictionaryFields_AreIgnored()
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));
        var fields = new KeyValuePair<string, string>[] { new("available-dictionary", Hash(DictionaryBytes)), new("Available-Dictionary", Hash(DictionaryBytes)) };

        var lookup = await rules.FindAsync(new HttpRequest("GET", "/a", null, fields, new NoBody()), [], TestContext.CancellationToken);

        Assert.AreSame(CompressionDictionaryLookup.NotAsked, lookup);
    }

    [TestMethod]
    public async Task FindAsync_FieldNameAndPaddingAroundTheValue_AreTolerated()
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));
        var fields = new KeyValuePair<string, string>[] { new("AVAILABLE-DICTIONARY", "  " + Hash(DictionaryBytes) + " ") };

        var lookup = await rules.FindAsync(new HttpRequest("GET", "/a", null, fields, new NoBody()), [], TestContext.CancellationToken);

        Assert.IsTrue(lookup.IsFound);
    }

    [TestMethod]
    [DataRow("\"dictionary-12345\"", "dictionary-12345")]
    [DataRow("dictionary-12345", null)]
    [DataRow("\"bad\\n\"", null)]
    public async Task FindAsync_DictionaryId_IsReadAndNeverChecked(string field, string? expected)
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, "something-else"));

        var found = await rules.FindAsync(Request("/a", Hash(DictionaryBytes), [new("Dictionary-ID", field)]), [], TestContext.CancellationToken);
        var missed = await rules.FindAsync(Request("/a", Hash([1]), [new("Dictionary-ID", field)]), [], TestContext.CancellationToken);

        Assert.IsTrue(found.IsFound);
        Assert.AreEqual(expected, found.DictionaryId);
        Assert.AreEqual(expected, missed.DictionaryId);
    }

    [TestMethod]
    public async Task FindAsync_NoDictionaryId_HasNone()
    {
        var lookup = await Rules(Rule("/dict.bin", "/*", null, null)).FindAsync(Request("/a", Hash(DictionaryBytes)), [], TestContext.CancellationToken);

        Assert.IsNull(lookup.DictionaryId);
    }

    [TestMethod]
    [DataRow("cross-site", "cors", "https://app.example", "*", true)]
    [DataRow("cross-site", "cors", "https://app.example", "https://app.example", true)]
    [DataRow("same-site", "cors", "https://app.example", "https://other.example", false)]
    [DataRow("cross-site", "cors", "https://app.example", null, false)]
    [DataRow("cross-site", "cors", null, "*", false)]
    [DataRow("cross-site", "no-cors", "https://app.example", "*", false)]
    [DataRow("cross-site", "websocket", null, null, false)]
    [DataRow("cross-site", "navigate", null, null, true)]
    [DataRow("cross-site", "same-origin", null, null, true)]
    [DataRow("cross-site", null, null, null, true)]
    [DataRow("same-origin", "cors", null, null, true)]
    [DataRow(null, "cors", null, null, true)]
    [DataRow("CROSS-SITE", "CORS", "https://app.example", "*", true)]
    public async Task FindAsync_CrossOriginRequest_GetsADictionaryAnswerOnlyWhenTheCorsCheckPasses(string? site, string? mode, string? origin, string? allowOrigin, bool allowed)
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));
        var fields = new List<KeyValuePair<string, string>>();
        AddIfPresent(fields, "Sec-Fetch-Site", site);
        AddIfPresent(fields, "Sec-Fetch-Mode", mode);
        AddIfPresent(fields, "Origin", origin);
        var responseFields = new List<KeyValuePair<string, string>> { new("Server", "surl") };
        AddIfPresent(responseFields, "Access-Control-Allow-Origin", allowOrigin);

        var lookup = await rules.FindAsync(Request("/a", Hash(DictionaryBytes), fields), responseFields, TestContext.CancellationToken);

        Assert.AreEqual(allowed, lookup.IsFound);
        Assert.AreEqual(allowed ? null : "cors", lookup.MissReason);
        Assert.AreEqual(allowed, CompressionDictionaryRules.AllowsDictionaryCompression(Request("/a", Hash(DictionaryBytes), fields), responseFields));
    }

    [TestMethod]
    public void RuleForDictionaryAt_ExactPath_FindsTheRule()
    {
        var rules = Rules(Rule("/dict.bin", "/*", null, null));

        Assert.AreEqual("/dict.bin", rules.RuleForDictionaryAt("/dict.bin")!.Path);
        Assert.IsNull(rules.RuleForDictionaryAt("/dict.bin/"));
        Assert.IsNull(rules.RuleForDictionaryAt("/other"));
    }

    [TestMethod]
    public void Constructor_MoreThanTheLimit_Throws()
    {
        var store = Store(FileSystem());
        var rule = Rule("/dict.bin", "/*", null, null);

        Assert.IsNotNull(new CompressionDictionaryRules(store, Enumerable.Repeat(rule, CompressionDictionaryRules.MaxRules).ToArray()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CompressionDictionaryRules(store, Enumerable.Repeat(rule, CompressionDictionaryRules.MaxRules + 1).ToArray()));
    }

    [TestMethod]
    public async Task NullArguments_Throw()
    {
        var rules = Rules();
        var request = Request("/a", Hash(DictionaryBytes));

        Assert.ThrowsExactly<ArgumentNullException>(() => new CompressionDictionaryRules(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CompressionDictionaryRules(Store(FileSystem()), null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => rules.FindAsync(null!, [], TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => rules.FindAsync(request, null!, TestContext.CancellationToken));
        Assert.ThrowsExactly<ArgumentNullException>(() => CompressionDictionaryRules.AllowsDictionaryCompression(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => CompressionDictionaryRules.AllowsDictionaryCompression(request, null!));
    }

    internal static string Hash(byte[] bytes) => ":" + Convert.ToBase64String(SHA256.HashData(bytes)) + ":";

    internal static HttpRequest Request(string target, string availableDictionary, IReadOnlyList<KeyValuePair<string, string>>? more = null) =>
        new("GET", target, "127.0.0.1", [new("Available-Dictionary", availableDictionary), .. more ?? []], new NoBody());

    internal static UnitTestInMemoryContentFileSystem FileSystem() => new UnitTestInMemoryContentFileSystem()
        .AddDirectory(Root)
        .AddFile(Path.Join(Root, "dict.bin"), DictionaryBytes, FileTime);

    internal static ContentStore Store(UnitTestInMemoryContentFileSystem fileSystem) =>
        new(Root, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot);

    private static CompressionDictionaryRules Rules(params CompressionDictionaryRule[] rules) => Rules(FileSystem(), rules);

    private static CompressionDictionaryRules Rules(UnitTestInMemoryContentFileSystem fileSystem, params CompressionDictionaryRule[] rules) =>
        new(Store(fileSystem), rules);

    private static CompressionDictionaryRule Rule(string path, string? match, IReadOnlyList<string>? destinations, string? id) =>
        CompressionDictionaryRuleTests.Rule(path, match, destinations, id);

    private static void AddIfPresent(List<KeyValuePair<string, string>> fields, string name, string? value)
    {
        if (value is not null)
        {
            fields.Add(new(name, value));
        }
    }

    internal sealed class NoBody : IHttpRequestBody
    {
        public bool IsAnnounced => false;

        public long? AnnouncedLength => null;

        public bool IsReadable => false;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The lookup discarded the request body.");

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The lookup copied the request body.");
    }
}
