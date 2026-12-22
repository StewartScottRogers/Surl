using System.Xml.Linq;

namespace Surl.WebDav;

[TestClass]
public sealed class WebDavStateTests
{
    private static readonly XNamespace Test = "urn:test";

    private static DeadPropertyInstruction Set(string name, string value = "v") => new(true, new XElement(Test + name, value));

    private static DeadPropertyInstruction Remove(string name) => new(false, new XElement(Test + name));

    [TestMethod]
    public void NullArguments_Throw()
    {
        var state = new WebDavState();

        Assert.ThrowsExactly<ArgumentNullException>(() => state.PropertiesOf(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => state.Apply(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => state.Apply("/a", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => state.DropTree(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => state.Restore(null!));
    }

    [TestMethod]
    public void Apply_SetsInOrderAndReplacesInPlace()
    {
        var state = new WebDavState();

        Assert.AreEqual(-1, state.Apply("/a", [Set("one", "1"), Set("two", "2")]));
        Assert.AreEqual(-1, state.Apply("/a", [Set("one", "uno")]));

        IReadOnlyList<XElement> held = state.PropertiesOf("/a");
        CollectionAssert.AreEqual(new[] { "one", "two" }, held.Select(property => property.Name.LocalName).ToArray());
        Assert.AreEqual("uno", held[0].Value);
        Assert.IsEmpty(state.PropertiesOf("/other"));
    }

    [TestMethod]
    public void PropertiesOf_ReturnsCopies()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("one", "1")]);

        state.PropertiesOf("/a")[0].Value = "changed";

        Assert.AreEqual("1", state.PropertiesOf("/a")[0].Value);
    }

    [TestMethod]
    public void Apply_RemoveDropsAPropertyAndRemovingAMissingOneSucceeds()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("one"), Set("two")]);

        Assert.AreEqual(-1, state.Apply("/a", [Remove("one"), Remove("never")]));

        CollectionAssert.AreEqual(new[] { "two" }, state.PropertiesOf("/a").Select(property => property.Name.LocalName).ToArray());
        Assert.AreEqual(-1, state.Apply("/a", [Remove("two")]));
        Assert.IsEmpty(state.PropertiesOf("/a"));
    }

    [TestMethod]
    public void Apply_ValueOverTheLimit_RefusesTheInstructionAndChangesNothing()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("keep", "1")]);

        int refused = state.Apply("/a", [Remove("keep"), Set("big", new string('x', WebDavState.MaxValueBytes))]);

        Assert.AreEqual(1, refused);
        Assert.HasCount(1, state.PropertiesOf("/a"));
    }

    [TestMethod]
    public void Apply_ValueOfTheLimit_Fits()
    {
        var state = new WebDavState();
        int markupBytes = System.Text.Encoding.UTF8.GetByteCount(new XElement(Test + "big", string.Empty).ToString(SaveOptions.DisableFormatting));
        string value = new('x', WebDavState.MaxValueBytes - markupBytes);

        Assert.AreEqual(-1, state.Apply("/a", [Set("big", value)]));
        Assert.AreEqual(0, state.Apply("/b", [Set("big", value + "x")]));
    }

    [TestMethod]
    public void Apply_SixtyFiveProperties_RefusesTheSixtyFifth()
    {
        var state = new WebDavState();
        DeadPropertyInstruction[] sixtyFour = [.. Enumerable.Range(0, WebDavState.MaxPropertiesPerResource).Select(index => Set("p" + index))];
        Assert.AreEqual(-1, state.Apply("/a", sixtyFour));

        Assert.AreEqual(0, state.Apply("/a", [Set("extra")]));
        Assert.AreEqual(-1, state.Apply("/a", [Set("p0", "replaced")]));
        Assert.AreEqual(-1, state.Apply("/a", [Remove("p1"), Set("extra")]));
    }

    [TestMethod]
    public void Apply_PastTheTotalLimit_Refuses()
    {
        var state = new WebDavState();
        int perResource = WebDavState.MaxPropertiesPerResource;
        int resources = WebDavState.MaxPropertiesInAll / perResource;
        for (int resource = 0; resource < resources; resource++)
        {
            Assert.AreEqual(-1, state.Apply("/r" + resource, [.. Enumerable.Range(0, perResource).Select(index => Set("p" + index))]));
        }

        int rest = WebDavState.MaxPropertiesInAll - (resources * perResource);
        Assert.AreEqual(-1, state.Apply("/tail", [.. Enumerable.Range(0, rest).Select(index => Set("p" + index))]));

        Assert.AreEqual(0, state.Apply("/more", [Set("one")]));
        state.DropTree("/r0");
        Assert.AreEqual(-1, state.Apply("/more", [Set("one")]));
    }

    [TestMethod]
    public void DropTree_DropsTheResourceAndEverythingUnderItOnly()
    {
        var state = new WebDavState();
        foreach (string path in new[] { "/a", "/a/b", "/a/b/c", "/ab", "/z" })
        {
            state.Apply(path, [Set("p")]);
        }

        state.DropTree("/a");

        Assert.IsEmpty(state.PropertiesOf("/a"));
        Assert.IsEmpty(state.PropertiesOf("/a/b"));
        Assert.IsEmpty(state.PropertiesOf("/a/b/c"));
        Assert.HasCount(1, state.PropertiesOf("/ab"));
        Assert.HasCount(1, state.PropertiesOf("/z"));
    }

    [TestMethod]
    public void DropTree_OfTheRoot_DropsEverything()
    {
        var state = new WebDavState();
        state.Apply("/", [Set("p")]);
        state.Apply("/a", [Set("p")]);

        state.DropTree("/");

        Assert.IsEmpty(state.PropertiesOf("/"));
        Assert.IsEmpty(state.PropertiesOf("/a"));
    }

    [TestMethod]
    public void Reset_ForgetsEverythingAndFreesTheTotal()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("p")]);

        state.Reset();

        Assert.IsEmpty(state.PropertiesOf("/a"));
        Assert.IsEmpty(state.Snapshot().DeadProperties);
    }

    [TestMethod]
    public void SnapshotAndRestore_PutBackTheDeadPropertiesAndDropTheLaterOnes()
    {
        var state = new WebDavState();
        state.Apply("/b", [Set("two", "2")]);
        state.Apply("/a", [new DeadPropertyInstruction(true, XElement.Parse("<x:one xmlns:x='urn:test'>  <x:inner> 1 </x:inner> </x:one>", LoadOptions.PreserveWhitespace)), Set("two")]);
        WebDavStateSnapshot snapshot = state.Snapshot();
        state.Apply("/later", [Set("p")]);
        state.Apply("/a", [Remove("two")]);

        state.Restore(snapshot);

        CollectionAssert.AreEqual(new[] { "/a", "/a", "/b" }, snapshot.DeadProperties.Select(entry => entry.Path).ToArray());
        Assert.IsEmpty(state.PropertiesOf("/later"));
        CollectionAssert.AreEqual(new[] { "one", "two" }, state.PropertiesOf("/a").Select(property => property.Name.LocalName).ToArray());
        Assert.AreEqual("   1  ", state.PropertiesOf("/a")[0].Value);
        CollectionAssert.AreEqual(snapshot.DeadProperties.ToArray(), state.Snapshot().DeadProperties.ToArray());
    }

    [TestMethod]
    public void CopyAndMoveProperties_NullArguments_Throw()
    {
        var state = new WebDavState();

        Assert.ThrowsExactly<ArgumentNullException>(() => state.CopyProperties(null!, "/b"));
        Assert.ThrowsExactly<ArgumentNullException>(() => state.CopyProperties("/a", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => state.MoveProperties(null!, "/b"));
        Assert.ThrowsExactly<ArgumentNullException>(() => state.MoveProperties("/a", null!));
    }

    [TestMethod]
    public void CopyProperties_ReplacesTheCopiesOwnAndKeepsTheOriginal()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("one", "1"), Set("two", "2")]);
        state.Apply("/b", [Set("old")]);

        Assert.IsTrue(state.CopyProperties("/a", "/b"));
        Assert.IsTrue(state.CopyProperties("/none", "/c"));

        CollectionAssert.AreEqual(new[] { "one", "two" }, state.PropertiesOf("/b").Select(property => property.Name.LocalName).ToArray());
        Assert.HasCount(2, state.PropertiesOf("/a"));
        Assert.IsEmpty(state.PropertiesOf("/c"));
        Assert.HasCount(4, state.Snapshot().DeadProperties);
    }

    [TestMethod]
    public void CopyProperties_PastTheLimitInAll_ReturnsFalseAndCopiesNothing()
    {
        var state = new WebDavState();
        for (int resource = 0; resource < WebDavState.MaxPropertiesInAll / WebDavState.MaxPropertiesPerResource; resource++)
        {
            state.Apply("/r" + resource, [.. Enumerable.Range(0, WebDavState.MaxPropertiesPerResource).Select(index => Set("p" + index))]);
        }

        state.Apply("/rest", [.. Enumerable.Range(0, (WebDavState.MaxPropertiesInAll % WebDavState.MaxPropertiesPerResource) - 1).Select(index => Set("p" + index))]);
        state.Apply("/a", [Set("x")]);

        Assert.IsFalse(state.CopyProperties("/a", "/copy"));
        Assert.IsEmpty(state.PropertiesOf("/copy"));
    }

    [TestMethod]
    public void MoveProperties_ReKeysTheResourceAndEverythingUnderItOnly()
    {
        var state = new WebDavState();
        state.Apply("/a", [Set("one")]);
        state.Apply("/a/x", [Set("two")]);
        state.Apply("/ab", [Set("three")]);

        state.MoveProperties("/a", "/z/");

        Assert.IsEmpty(state.PropertiesOf("/a"));
        Assert.IsEmpty(state.PropertiesOf("/a/x"));
        Assert.AreEqual("one", state.PropertiesOf("/z")[0].Name.LocalName);
        Assert.AreEqual("two", state.PropertiesOf("/z/x")[0].Name.LocalName);
        Assert.AreEqual("three", state.PropertiesOf("/ab")[0].Name.LocalName);
        Assert.HasCount(3, state.Snapshot().DeadProperties);
    }
}
