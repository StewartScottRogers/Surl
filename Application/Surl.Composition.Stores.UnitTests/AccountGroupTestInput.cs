namespace Surl.Composition.Stores;

/// <summary>Reads <c>name=member,member,@group</c> text into the groups and members <see cref="AccountGroupExpansion"/> takes.</summary>
internal static class AccountGroupTestInput
{
    public static AccountGroupDefinition[] Groups(params string[] written) =>
        [.. written.Select(text =>
        {
            var separator = text.IndexOf('=');
            return new AccountGroupDefinition(text[..separator], Members(text[(separator + 1)..].Split(',')));
        })];

    public static AccountGroupMember[] Members(params string[] written) =>
        [.. written.Select(member => member.StartsWith('@') ? new AccountGroupMember(member[1..], IsGroup: true) : new AccountGroupMember(member, IsGroup: false))];
}
