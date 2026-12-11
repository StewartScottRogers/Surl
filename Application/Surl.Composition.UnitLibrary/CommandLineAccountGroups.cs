using Surl.Cli;
using Surl.Composition.Stores;

namespace Surl.Composition;

/// <summary>
/// Reads the command line's groups and members into <see cref="AccountGroupExpansion"/>, which holds no command-line type
/// (ADR-0206 decision 8): it maps each <see cref="ConfiguredGroup"/> and <see cref="ConfiguredMember"/> to the expansion's own
/// plain types and calls it.
/// </summary>
internal static class CommandLineAccountGroups
{
    /// <summary>Expands <paramref name="groups"/> over <paramref name="accountNames"/>, as <see cref="AccountGroupExpansion.Compose"/> does.</summary>
    /// <param name="groups">Every <c>--group</c>, in command-line order, no name twice.</param>
    /// <param name="accountNames">Every account's name: <c>--user</c>, then <c>--user-file</c>.</param>
    /// <param name="takesUnknownNamesAsDirectoryAccounts">Whether <c>--user-ldap</c> is given.</param>
    /// <returns>The expansion; or null and the refusal after <c>surl: </c>.</returns>
    public static (AccountGroupExpansion? Expansion, string? FailureMessage) Compose(
        IReadOnlyList<ConfiguredGroup> groups, IEnumerable<string> accountNames, bool takesUnknownNamesAsDirectoryAccounts = false)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return AccountGroupExpansion.Compose(
            [.. groups.Select(group => new AccountGroupDefinition(group.Name, MembersOf(group.Members)))],
            accountNames,
            takesUnknownNamesAsDirectoryAccounts);
    }

    /// <summary>Turns a command-line member list into the account names it reaches, as <see cref="AccountGroupExpansion.Expand"/> does.</summary>
    /// <param name="expansion">The expansion to read the members against.</param>
    /// <param name="optionName">The option the list belongs to, its long name without <c>--</c>, for the refusal.</param>
    /// <param name="members">The members as written.</param>
    /// <param name="accounts">The account names reached; empty when refused.</param>
    /// <returns>Null, or the refusal after <c>surl: </c> for the first member naming no account or group.</returns>
    public static string? Expand(
        this AccountGroupExpansion expansion, string optionName, IReadOnlyList<ConfiguredMember> members, out IReadOnlySet<string> accounts)
    {
        ArgumentNullException.ThrowIfNull(members);
        return expansion.Expand(optionName, MembersOf(members), out accounts);
    }

    private static IReadOnlyList<AccountGroupMember> MembersOf(IReadOnlyList<ConfiguredMember> members) =>
        [.. members.Select(member => new AccountGroupMember(member.Name, member.IsGroup))];
}
