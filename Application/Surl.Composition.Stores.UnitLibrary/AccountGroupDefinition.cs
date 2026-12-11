namespace Surl.Composition.Stores;

/// <summary>
/// One group as <see cref="AccountGroupExpansion"/> reads it: a name and the members written for it, accounts and
/// <c>@group</c>s, in order. <c>Surl.Composition</c> maps each <c>--group</c> of the command line to one.
/// </summary>
/// <param name="Name">The group's name.</param>
/// <param name="Members">The members as written, in order.</param>
public sealed record AccountGroupDefinition(string Name, IReadOnlyList<AccountGroupMember> Members);
