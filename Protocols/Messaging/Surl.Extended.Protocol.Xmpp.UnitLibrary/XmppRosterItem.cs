namespace Surl.Extended.Protocol.Xmpp;

/// <summary>
/// One contact of an account's roster (RFC 6121 section 2.1.2), as <see cref="XmppAccountBook"/> holds it.
/// </summary>
/// <param name="Contact">The contact's bare JID, lower-cased.</param>
/// <param name="Name">The name the account gave the contact, or <see langword="null"/>.</param>
/// <param name="Subscription">One of <c>none</c>, <c>to</c>, <c>from</c> and <c>both</c>.</param>
/// <param name="Groups">The groups the contact is in, in the order given.</param>
/// <param name="PendingOut">The account asked to subscribe to the contact's presence and has no answer yet (RFC 6121 2.1.2.2, <c>ask='subscribe'</c>).</param>
/// <param name="PendingIn">The contact asked to subscribe to the account's presence and has no answer yet (RFC 6121 3.1.3).</param>
public sealed record XmppRosterItem(
    string Contact, string? Name, string Subscription, IReadOnlyList<string> Groups, bool PendingOut = false, bool PendingIn = false);
