namespace Surl.Composition.Stores;

/// <summary>
/// One member of a member list as <see cref="AccountGroupExpansion"/> reads it: an account name, or a group name written with a
/// leading <c>@</c>. The command line's own member type is mapped to this one by <c>Surl.Composition</c>, so this library never
/// references <c>Surl.Cli</c> (ADR-0206 decision 8).
/// </summary>
/// <param name="Name">The account or group name, without the <c>@</c>.</param>
/// <param name="IsGroup">Whether the member was written <c>@name</c> and so names a group.</param>
public sealed record AccountGroupMember(string Name, bool IsGroup)
{
    /// <summary>The member as a refusal names it: <c>@name</c> for a group, the account name otherwise.</summary>
    public string AsWritten => IsGroup ? "@" + Name : Name;
}
