using System.Text.Json;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// <see cref="StoreChangeName"/>: the snake_case rule, ordinal equality and the well-known name of each
/// <see cref="StoreChange"/> member (ADR-0200 decision 6).
/// </summary>
[TestClass]
public sealed class StoreChangeNameTests
{
    [TestMethod]
    [DataRow("event_moved")]
    [DataRow("a")]
    [DataRow("v2_added")]
    [DataRow("abcdefghijklmnopqrstuvwxyz012345")]
    public void Constructor_SnakeCase_IsAccepted(string text)
    {
        Assert.AreEqual(text, new StoreChangeName(text).Text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Event")]
    [DataRow("eventMoved")]
    [DataRow("1event")]
    [DataRow("_event")]
    [DataRow("event__moved")]
    [DataRow("event_")]
    [DataRow("event-moved")]
    [DataRow("abcdefghijklmnopqrstuvwxyz0123456")]
    [DataRow("événement")]
    public void Constructor_BreakingTheRule_ThrowsArgumentException(string text)
    {
        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => new StoreChangeName(text));

        Assert.AreEqual("text", thrown.ParamName);
    }

    [TestMethod]
    public void Constructor_Null_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new StoreChangeName(null!));
    }

    [TestMethod]
    public void TryCreate_ValidText_ReturnsTheName()
    {
        Assert.IsTrue(StoreChangeName.TryCreate("event_moved", out StoreChangeName name));
        Assert.AreEqual("event_moved", name.Text);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Event")]
    public void TryCreate_InvalidText_ReturnsFalseAndDefault(string? text)
    {
        Assert.IsFalse(StoreChangeName.TryCreate(text, out StoreChangeName name));
        Assert.AreEqual(default, name);
    }

    [TestMethod]
    public void Default_IsNotAName_AndHasEmptyText()
    {
        StoreChangeName name = default;

        Assert.AreEqual(string.Empty, name.Text);
        Assert.AreEqual(string.Empty, name.ToString());
        Assert.IsFalse(name.IsWellKnown);
    }

    [TestMethod]
    public void Conversion_EveryStoreChange_IsItsSnakeCaseName_AndRoundTrips()
    {
        StoreChange[] members = Enum.GetValues<StoreChange>();

        Assert.HasCount(21, members);
        foreach (StoreChange member in members)
        {
            StoreChangeName name = member;

            Assert.AreEqual(JsonNamingPolicy.SnakeCaseLower.ConvertName(member.ToString()), name.Text);
            Assert.IsTrue(name.IsWellKnown);
            Assert.IsTrue(name.TryGetStoreChange(out StoreChange roundTripped));
            Assert.AreEqual(member, roundTripped);
        }
    }

    [TestMethod]
    public void Conversion_SpotChecks_MatchTheSpellingsTheHostsWrite()
    {
        Assert.AreEqual("account_added", StoreChangeName.AccountAdded.Text);
        Assert.AreEqual("metadata_stored", StoreChangeName.MetadataStored.Text);
        Assert.AreEqual("made_read_only", StoreChangeName.MadeReadOnly.Text);
        Assert.AreEqual("written", StoreChangeName.Written.Text);
    }

    [TestMethod]
    public void Conversion_UndefinedMember_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => (StoreChangeName)(StoreChange)999);
    }

    [TestMethod]
    public void StaticProperties_EachIsItsMember()
    {
        static StoreChange Single(StoreChangeName name)
        {
            Assert.IsTrue(name.TryGetStoreChange(out StoreChange change));
            return change;
        }

        Assert.AreEqual(StoreChange.Written, Single(StoreChangeName.Written));
        Assert.AreEqual(StoreChange.Deleted, Single(StoreChangeName.Deleted));
        Assert.AreEqual(StoreChange.Delivered, Single(StoreChangeName.Delivered));
        Assert.AreEqual(StoreChange.Published, Single(StoreChangeName.Published));
        Assert.AreEqual(StoreChange.Enqueued, Single(StoreChangeName.Enqueued));
        Assert.AreEqual(StoreChange.Acknowledged, Single(StoreChangeName.Acknowledged));
        Assert.AreEqual(StoreChange.AccountAdded, Single(StoreChangeName.AccountAdded));
        Assert.AreEqual(StoreChange.AccountRemoved, Single(StoreChangeName.AccountRemoved));
        Assert.AreEqual(StoreChange.Seeded, Single(StoreChangeName.Seeded));
        Assert.AreEqual(StoreChange.Reset, Single(StoreChangeName.Reset));
        Assert.AreEqual(StoreChange.Restored, Single(StoreChangeName.Restored));
        Assert.AreEqual(StoreChange.Renamed, Single(StoreChangeName.Renamed));
        Assert.AreEqual(StoreChange.Created, Single(StoreChangeName.Created));
        Assert.AreEqual(StoreChange.MetadataStored, Single(StoreChangeName.MetadataStored));
        Assert.AreEqual(StoreChange.Committed, Single(StoreChangeName.Committed));
        Assert.AreEqual(StoreChange.Bound, Single(StoreChangeName.Bound));
        Assert.AreEqual(StoreChange.Unbound, Single(StoreChangeName.Unbound));
        Assert.AreEqual(StoreChange.MadeReadOnly, Single(StoreChangeName.MadeReadOnly));
        Assert.AreEqual(StoreChange.MadeWritable, Single(StoreChangeName.MadeWritable));
        Assert.AreEqual("owner_changed", ((StoreChangeName)StoreChange.OwnerChanged).Text);
        Assert.AreEqual("link_created", ((StoreChangeName)StoreChange.LinkCreated).Text);
    }

    [TestMethod]
    public void WellKnown_ListsEveryMemberInDeclarationOrder()
    {
        StoreChangeName[] expected = [.. Enum.GetValues<StoreChange>().Select(member => (StoreChangeName)member)];

        CollectionAssert.AreEqual(expected, StoreChangeName.WellKnown.ToArray());
    }

    [TestMethod]
    public void IsWellKnown_CustomName_IsFalseAndTryGetStoreChangeFails()
    {
        StoreChangeName name = new("event_moved");

        Assert.IsFalse(name.IsWellKnown);
        Assert.IsFalse(name.TryGetStoreChange(out _));
    }

    [TestMethod]
    public void Equality_IsOrdinalOverText()
    {
        StoreChangeName first = new("event_moved");
        StoreChangeName same = new("event_moved");
        StoreChangeName other = new("event_copied");

        Assert.IsTrue(first == same);
        Assert.IsFalse(first != same);
        Assert.IsTrue(first != other);
        Assert.IsTrue(first.Equals((object)same));
        Assert.IsFalse(first.Equals((object)other));
        Assert.IsFalse(first.Equals("event_moved"));
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
    }

    [TestMethod]
    public void CompareTo_IsOrdinal()
    {
        Assert.IsLessThan(0, new StoreChangeName("a").CompareTo(new StoreChangeName("b")));
        Assert.IsGreaterThan(0, new StoreChangeName("b").CompareTo(new StoreChangeName("a")));
        Assert.AreEqual(0, new StoreChangeName("a").CompareTo(new StoreChangeName("a")));
    }

    [TestMethod]
    public void ToString_IsTheText()
    {
        Assert.AreEqual("event_moved", new StoreChangeName("event_moved").ToString());
    }
}
