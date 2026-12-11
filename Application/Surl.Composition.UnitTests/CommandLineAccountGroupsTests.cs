using Surl.Cli;
using Surl.Composition.Stores;

namespace Surl.Composition;

[TestClass]
public sealed class CommandLineAccountGroupsTests
{
    private static readonly string[] Accounts = ["alice", "bob"];

    [TestMethod]
    public void Compose_NullGroups_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => CommandLineAccountGroups.Compose(null!, Accounts));

    [TestMethod]
    public void Compose_GroupsOfTheCommandLine_ExpandsThemOverTheAccounts()
    {
        var groups = new[] { new ConfiguredGroup("ops", [new ConfiguredMember("alice", false), new ConfiguredMember("bob", false)]) };

        var (expansion, failure) = CommandLineAccountGroups.Compose(groups, Accounts);

        Assert.IsNull(failure);
        CollectionAssert.AreEquivalent(Accounts, expansion!.Groups[0].Value.ToArray());
    }

    [TestMethod]
    public void Compose_MemberNamingNothing_RefusesItAsWritten()
    {
        var groups = new[] { new ConfiguredGroup("ops", [new ConfiguredMember("ghost", true)]) };

        var (expansion, failure) = CommandLineAccountGroups.Compose(groups, Accounts);

        Assert.IsNull(expansion);
        Assert.AreEqual(AccountGroupExpansion.MemberNamesNothing("group", "@ghost"), failure);
    }

    [TestMethod]
    public void Expand_MembersOfTheCommandLine_ReachesTheirAccounts()
    {
        var expansion = CommandLineAccountGroups.Compose(
            [new ConfiguredGroup("ops", [new ConfiguredMember("bob", false)])], Accounts).Expansion!;

        var failure = expansion.Expand("share-access", [new ConfiguredMember("alice", false), new ConfiguredMember("ops", true)], out var accounts);

        Assert.IsNull(failure);
        CollectionAssert.AreEquivalent(Accounts, accounts.ToArray());
    }

    [TestMethod]
    public void Expand_MemberNamingNothing_RefusesIt()
    {
        var expansion = CommandLineAccountGroups.Compose([], Accounts).Expansion!;

        var failure = expansion.Expand("share-access", [new ConfiguredMember("ghost", false)], out var accounts);

        Assert.AreEqual(AccountGroupExpansion.MemberNamesNothing("share-access", "ghost"), failure);
        Assert.IsEmpty(accounts);
    }

    [TestMethod]
    public void Expand_NullMembers_Throws()
    {
        var expansion = CommandLineAccountGroups.Compose([], Accounts).Expansion!;

        Assert.ThrowsExactly<ArgumentNullException>(() => expansion.Expand("share-access", (IReadOnlyList<ConfiguredMember>)null!, out _));
    }
}
