using System.Text;
using System.Xml.Linq;

namespace Surl.WebDav;

[TestClass]
public sealed class WebDavLockPartsTests
{
    private static readonly XNamespace Dav = "DAV:";

    [TestMethod]
    [DataRow("(<urn:uuid:a>)", 1, null)]
    [DataRow("(<urn:uuid:a> [\"tag\"]) (Not <urn:uuid:b>)", 2, null)]
    [DataRow("(not<urn:uuid:a>)", 1, null)]
    [DataRow("</a%20b> (<t1>) (<t2>)", 2, "/a%20b")]
    [DataRow("<http://host/a/b/> (<t1>)", 1, "/a/b")]
    [DataRow("<nonsense> (<t1>)", 1, "")]
    public void Parse_ReadsTaggedAndUntaggedLists(string value, int count, string? firstTag)
    {
        IReadOnlyList<WebDavIfList>? lists = WebDavIfField.Parse(value);

        Assert.AreEqual(count, lists!.Count);
        Assert.AreEqual(firstTag, lists[0].TagKey);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("(")]
    [DataRow("()")]
    [DataRow("(<a>")]
    [DataRow("(<a")]
    [DataRow("(x)")]
    [DataRow("x")]
    [DataRow("(Not)")]
    [DataRow("(Not")]
    [DataRow("(<a>) </b> (<c>)")]
    [DataRow("</a> </b> (<c>)")]
    [DataRow("</a")]
    [DataRow("</a>")]
    [DataRow("(<a>) (")]
    public void Parse_Malformed_IsNull(string value)
    {
        Assert.IsNull(WebDavIfField.Parse(value));
    }

    [TestMethod]
    public void Parse_OverTheLimits_IsNull()
    {
        string manyLists = string.Concat(Enumerable.Repeat("(<a>)", WebDavIfField.MaxItems + 1));
        string manyConditions = "(" + string.Concat(Enumerable.Repeat("<a>", WebDavIfField.MaxItems + 1)) + ")";
        string tooLong = "(<" + new string('a', WebDavIfField.MaxLength) + ">)";

        Assert.IsNull(WebDavIfField.Parse(manyLists));
        Assert.IsNull(WebDavIfField.Parse(manyConditions));
        Assert.IsNull(WebDavIfField.Parse(tooLong));
        Assert.IsNotNull(WebDavIfField.Parse(string.Concat(Enumerable.Repeat("(<a>)", WebDavIfField.MaxItems))));
    }

    [TestMethod]
    public void Evaluate_ANotCondition_AndAnEntityTagAreJudgedAgainstWhatIsCurrent()
    {
        IReadOnlyList<WebDavIfList> lists = WebDavIfField.Parse("(<t1>) (Not <t2> [\"e\"])")!;

        WebDavIfOutcome both = WebDavIfField.Evaluate(lists, "/a", "\"e\"", ["t1"]);
        WebDavIfOutcome noTag = WebDavIfField.Evaluate(lists, "/a", null, ["t2"]);
        WebDavIfOutcome none = WebDavIfField.Evaluate(lists, "/a", "\"other\"", []);

        Assert.IsTrue(both.IsSatisfied);
        CollectionAssert.AreEquivalent(new[] { "t1" }, both.SubmittedTokens.ToArray());
        Assert.IsFalse(noTag.IsSatisfied);
        Assert.IsTrue(noTag.HasApplicableList);
        Assert.IsFalse(none.IsSatisfied);
    }

    [TestMethod]
    public void Evaluate_AListTaggedWithAnotherResource_DoesNotApply()
    {
        IReadOnlyList<WebDavIfList> lists = WebDavIfField.Parse("</other> (<t1>)")!;

        WebDavIfOutcome outcome = WebDavIfField.Evaluate(lists, "/a", null, ["t1"]);

        Assert.IsFalse(outcome.HasApplicableList);
        Assert.IsFalse(outcome.IsSatisfied);
        Assert.IsEmpty(outcome.SubmittedTokens);
    }

    [TestMethod]
    public void PositiveTokens_SkipsNotAndEntityTags()
    {
        IReadOnlyList<WebDavIfList> lists = WebDavIfField.Parse("(<a> Not <b> [\"e\"]) (<c>)")!;

        CollectionAssert.AreEqual(new[] { "a", "c" }, WebDavIfField.PositiveTokens(lists).ToArray());
    }

    [TestMethod]
    [DataRow(null, 600)]
    [DataRow("", 600)]
    [DataRow("Second-30", 30)]
    [DataRow("second-5", 5)]
    [DataRow("Infinite, Second-4100", 3600)]
    [DataRow("Second-0", 1)]
    [DataRow("Infinite", 600)]
    [DataRow("Second-abc, Second-7", 7)]
    [DataRow("Second-99999999999999999999", 600)]
    public void WebDavTimeoutField_Read_GivesTheSecondsToGrant(string? value, int expected)
    {
        Assert.AreEqual(expected, WebDavTimeoutField.Read(value));
    }

    private static LockInfo? Info(string xml) => LockInfoReader.Read(Encoding.UTF8.GetBytes(xml));

    [TestMethod]
    public void LockInfoReader_ReadsScopeAndTheOwnerVerbatim()
    {
        LockInfo? exclusive = Info(LockTestKit.ExclusiveBody);
        LockInfo? shared = Info(LockTestKit.SharedBody);

        Assert.IsTrue(exclusive!.IsExclusive);
        StringAssert.Contains(exclusive.OwnerXml, "http://example.org/~ejw/contact.html");
        Assert.IsFalse(shared!.IsExclusive);
        Assert.IsNull(shared.OwnerXml);
    }

    [TestMethod]
    [DataRow("not xml")]
    [DataRow("<D:other xmlns:D=\"DAV:\"/>")]
    [DataRow("<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope></D:lockinfo>")]
    [DataRow("<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:read/></D:locktype></D:lockinfo>")]
    [DataRow("<D:lockinfo xmlns:D=\"DAV:\"><D:locktype><D:write/></D:locktype></D:lockinfo>")]
    [DataRow("<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:other/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>")]
    [DataRow("<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/><D:shared/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>")]
    public void LockInfoReader_AnythingButAWriteLockOfAKnownScope_IsNull(string xml)
    {
        Assert.IsNull(Info(xml));
    }

    [TestMethod]
    public void LockInfoReader_AnOwnerPastTheLimit_IsNull()
    {
        string owner = new('o', LockInfoReader.MaxOwnerBytes);

        Assert.IsNull(Info(LockTestKit.SharedBody.Replace("</D:lockinfo>", "<D:owner>" + owner + "</D:owner></D:lockinfo>", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void WebDavLockXml_ActiveLock_HasEveryPartAndTheTimeLeft()
    {
        var held = new WebDavLock("urn:uuid:x", "/a", true, true, "<D:owner xmlns:D=\"DAV:\">me</D:owner>", "alice", LockTestKit.Start.AddSeconds(90.5));

        XElement active = WebDavLockXml.ActiveLock(held, LockTestKit.Start);

        Assert.AreEqual("write", active.Element(Dav + "locktype")!.Elements().Single().Name.LocalName);
        Assert.AreEqual("exclusive", active.Element(Dav + "lockscope")!.Elements().Single().Name.LocalName);
        Assert.AreEqual("infinity", active.Element(Dav + "depth")!.Value);
        Assert.AreEqual("me", active.Element(Dav + "owner")!.Value);
        Assert.AreEqual("Second-91", active.Element(Dav + "timeout")!.Value);
        Assert.AreEqual("urn:uuid:x", active.Element(Dav + "locktoken")!.Element(Dav + "href")!.Value);
        Assert.AreEqual("/a", active.Element(Dav + "lockroot")!.Element(Dav + "href")!.Value);
    }

    [TestMethod]
    public void WebDavLockXml_ASharedShallowLockWithNoOwnerAndNoTimeLeft()
    {
        var held = new WebDavLock("urn:uuid:x", "/a", false, false, null, null, LockTestKit.Start);

        XElement active = WebDavLockXml.ActiveLock(held, LockTestKit.Start.AddSeconds(5));

        Assert.AreEqual("shared", active.Element(Dav + "lockscope")!.Elements().Single().Name.LocalName);
        Assert.AreEqual("0", active.Element(Dav + "depth")!.Value);
        Assert.IsNull(active.Element(Dav + "owner"));
        Assert.AreEqual("Second-0", active.Element(Dav + "timeout")!.Value);
    }

    [TestMethod]
    public void WebDavLockXml_SupportedLock_NamesExclusiveAndSharedWriteLocks()
    {
        XElement supported = WebDavLockXml.SupportedLock();

        CollectionAssert.AreEqual(
            new[] { "exclusive", "shared" },
            supported.Elements(Dav + "lockentry").Select(entry => entry.Element(Dav + "lockscope")!.Elements().Single().Name.LocalName).ToArray());
    }
}
