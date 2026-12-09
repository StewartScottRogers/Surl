using System.Text.Json;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// <see cref="StoreName"/>: the validated, ordinal key of a shared store, and the well-known name of each
/// <see cref="StoreKind"/> member (ADR-0200 decision 1).
/// </summary>
[TestClass]
public sealed class StoreNameTests
{
    [TestMethod]
    [DataRow("a")]
    [DataRow("sql_tables")]
    [DataRow("v2_calendar")]
    [DataRow("abcdefghijklmnopqrstuvwxyz012345")]
    public void Constructor_ValidName_IsAccepted(string text)
    {
        Assert.AreEqual(text, new StoreName(text).Text);
        Assert.IsTrue(StoreName.TryCreate(text, out var name));
        Assert.AreEqual(text, name.Text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Mail")]
    [DataRow("mAil")]
    [DataRow("1mail")]
    [DataRow("_mail")]
    [DataRow("ma__il")]
    [DataRow("mail_")]
    [DataRow("abcdefghijklmnopqrstuvwxyz0123456")]
    [DataRow("café")]
    [DataRow("ma-il")]
    [DataRow("ma il")]
    public void Constructor_InvalidName_ThrowsArgumentExceptionNamingText(string text)
    {
        var thrown = Assert.ThrowsExactly<ArgumentException>(() => new StoreName(text));

        Assert.AreEqual("text", thrown.ParamName);
        Assert.IsFalse(StoreName.TryCreate(text, out var name));
        Assert.AreEqual(default, name);
    }

    [TestMethod]
    public void Constructor_Null_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new StoreName(null!));
        Assert.IsFalse(StoreName.TryCreate(null, out _));
    }

    [TestMethod]
    public void Default_IsNotAName_AndHasEmptyText()
    {
        var name = default(StoreName);

        Assert.AreEqual(string.Empty, name.Text);
        Assert.AreEqual(string.Empty, name.ToString());
        Assert.IsFalse(name.IsWellKnown);
        Assert.IsFalse(name.TryGetStoreKind(out _));
    }

    [TestMethod]
    public void WellKnown_EachStoreKind_HasItsSnakeCaseName()
    {
        var kinds = Enum.GetValues<StoreKind>();

        Assert.HasCount(13, kinds);
        Assert.HasCount(kinds.Length, StoreName.WellKnown);
        foreach (var kind in kinds)
        {
            StoreName name = kind;
            Assert.AreEqual(JsonNamingPolicy.SnakeCaseLower.ConvertName(kind.ToString()), name.Text);
            Assert.AreEqual(name, StoreName.WellKnown[(int)kind]);
            Assert.IsTrue(name.IsWellKnown);
        }
    }

    [TestMethod]
    public void WellKnownProperties_NameTheirStores()
    {
        StoreName[] named =
        [
            StoreName.Content, StoreName.Mail, StoreName.Bus, StoreName.Accounts, StoreName.Keyspace,
            StoreName.Directory, StoreName.Zones, StoreName.Exchanges, StoreName.Sessions, StoreName.Producers,
            StoreName.Uploads, StoreName.ProxyAccounts, StoreName.TlsSrpAccounts,
        ];

        CollectionAssert.AreEqual(StoreName.WellKnown.ToArray(), named);
        Assert.AreEqual("proxy_accounts", StoreName.ProxyAccounts.Text);
        Assert.AreEqual("tls_srp_accounts", StoreName.TlsSrpAccounts.Text);
    }

    [TestMethod]
    public void TryGetStoreKind_EveryMember_RoundTrips()
    {
        foreach (var kind in Enum.GetValues<StoreKind>())
        {
            StoreName name = kind;

            Assert.IsTrue(name.TryGetStoreKind(out var found));
            Assert.AreEqual(kind, found);
        }
    }

    [TestMethod]
    public void TryGetStoreKind_CustomName_IsNotWellKnown()
    {
        var name = new StoreName("sql_tables");

        Assert.IsFalse(name.IsWellKnown);
        Assert.IsFalse(name.TryGetStoreKind(out _));
    }

    [TestMethod]
    public void Conversion_UndefinedStoreKind_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            StoreName name = (StoreKind)99;
            _ = name;
        });
    }

    [TestMethod]
    public void Equality_IsOrdinalOverText()
    {
        var first = new StoreName("mail");
        var second = new StoreName("mail");
        var other = new StoreName("bus");

        Assert.IsTrue(first == second);
        Assert.IsFalse(first != second);
        Assert.IsTrue(first != other);
        Assert.IsTrue(first.Equals((object)second));
        Assert.IsFalse(first.Equals((object)"mail"));
        Assert.IsFalse(first.Equals(null));
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreEqual(StoreName.Mail, first);
        Assert.AreEqual("mail", first.ToString());
    }

    [TestMethod]
    public void CompareTo_IsOrdinal()
    {
        Assert.IsLessThan(0, new StoreName("a_b").CompareTo(new StoreName("ab")));
        Assert.IsGreaterThan(0, new StoreName("b").CompareTo(new StoreName("a")));
        Assert.AreEqual(0, new StoreName("a").CompareTo(new StoreName("a")));
    }
}
