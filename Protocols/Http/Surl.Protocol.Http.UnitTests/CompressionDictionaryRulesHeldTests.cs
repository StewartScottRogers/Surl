namespace Surl.Protocol.Http;

/// <summary>
/// The rules a server holds while it runs (ADR-0214 decision 8): adding, removing, listing with the hash of the file now,
/// the answers recorded, reset, snapshot and restore.
/// </summary>
[TestClass]
public sealed class CompressionDictionaryRulesHeldTests
{
    public TestContext TestContext { get; set; } = null!;

    private static CompressionDictionaryRules Held(params CompressionDictionaryRule[] configured) =>
        new(CompressionDictionaryRulesTests.Store(CompressionDictionaryRulesTests.FileSystem()), configured);

    private static CompressionDictionaryRule Rule(string path) => CompressionDictionaryRuleTests.Rule(path, null, null, null);

    [TestMethod]
    public void Add_APathHeldOrASeventeenthRule_IsRefused()
    {
        var rules = Held(Rule("/a"));
        rules.Add(Rule("/b"), keepOnReset: false);

        Assert.ThrowsExactly<InvalidOperationException>(() => rules.Add(Rule("/a"), keepOnReset: false));
        for (var index = 2; index < CompressionDictionaryRules.MaxRules; index++)
        {
            rules.Add(Rule($"/d{index}"), keepOnReset: false);
        }

        Assert.ThrowsExactly<InvalidOperationException>(() => rules.Add(Rule("/extra"), keepOnReset: false));
        Assert.ThrowsExactly<ArgumentNullException>(() => rules.Add(null!, keepOnReset: false));
    }

    [TestMethod]
    public void Remove_HeldAndNotHeld_SaysWhetherItRemoved()
    {
        var rules = Held(Rule("/a"));

        Assert.IsFalse(rules.Remove("/none"));
        Assert.IsTrue(rules.Remove("/a"));
        Assert.IsNull(rules.RuleForDictionaryAt("/a"));
        Assert.ThrowsExactly<ArgumentNullException>(() => rules.Remove(null!));
    }

    [TestMethod]
    public void RecordUse_PastTheLimit_KeepsTheNewestAndTellsSubscribers()
    {
        var rules = Held();
        var told = new List<CompressionDictionaryUse>();
        rules.UseRecorded += told.Add;

        for (var index = 0; index < CompressionDictionaryRules.MaxUses + 1; index++)
        {
            rules.RecordUse(new CompressionDictionaryUse($"/p{index}", "/d", "dcz", null, null, 1, 1));
        }

        Assert.HasCount(CompressionDictionaryRules.MaxUses, rules.Uses);
        Assert.AreEqual("/p1", rules.Uses[0].Path);
        Assert.HasCount(CompressionDictionaryRules.MaxUses + 1, told);
        Assert.IsTrue(told[0].WasUsed);
        Assert.ThrowsExactly<ArgumentNullException>(() => rules.RecordUse(null!));
    }

    [TestMethod]
    public async Task ListAsync_ReportsTheFileNow()
    {
        var rules = Held(Rule("/dict.bin"), Rule("/gone.bin"));

        var listings = await rules.ListAsync(TestContext.CancellationToken);

        Assert.AreEqual(64, listings[0].Sha256Hex!.Length);
        Assert.IsNotNull(listings[0].Size);
        Assert.IsNull(listings[1].Sha256Hex);
        Assert.IsNull(listings[1].Size);
        Assert.IsTrue(listings[0].KeepOnReset);
    }

    [TestMethod]
    public void ResetAndRestore_DropUnkeptRulesAndPutEveryRuleBack()
    {
        var rules = Held(Rule("/a"));
        rules.Add(Rule("/b"), keepOnReset: false);
        rules.RecordUse(new CompressionDictionaryUse("/p", null, "dcz", "cors", null, 0, 0));
        var (restore, byteCount) = rules.TakeSnapshot();

        rules.Reset();
        var afterReset = rules.Rules.Select(rule => rule.Path).ToArray();
        restore();

        CollectionAssert.AreEqual(new[] { "/a" }, afterReset);
        CollectionAssert.AreEqual(new[] { "/a", "/b" }, rules.Rules.Select(rule => rule.Path).ToArray());
        Assert.IsEmpty(rules.Uses);
        Assert.IsGreaterThan(0, byteCount);
    }
}
