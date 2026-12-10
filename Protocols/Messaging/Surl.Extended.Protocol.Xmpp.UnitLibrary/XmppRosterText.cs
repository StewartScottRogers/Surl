using System.Security;

namespace Surl.Extended.Protocol.Xmpp;

/// <summary>The <c>jabber:iq:roster</c> text the server writes (RFC 6121 sections 2.1.2, 2.1.3 and 2.1.6).</summary>
internal static class XmppRosterText
{
    /// <summary>
    /// A roster item as a client sees it: <c>jid</c>, <c>name</c>, <c>subscription</c>, <c>ask</c> while a request is
    /// waiting for an answer, then one <c>group</c> element each.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>
    /// The item's text, or <see langword="null"/> for a contact that only asked to subscribe (RFC 6121 3.1.3: such a
    /// request is not a roster item until the account approves it).
    /// </returns>
    public static string? Item(XmppRosterItem item)
    {
        if (item is { PendingIn: true, Subscription: "none", Name: null, PendingOut: false, Groups.Count: 0 })
        {
            return null;
        }

        var name = item.Name is null ? string.Empty : $" name='{Escaped(item.Name)}'";
        var ask = item.PendingOut ? " ask='subscribe'" : string.Empty;
        var groups = string.Concat(item.Groups.Select(group => $"<group>{Escaped(group)}</group>"));
        return $"<item jid='{Escaped(item.Contact)}'{name} subscription='{item.Subscription}'{ask}" + (groups.Length == 0 ? "/>" : $">{groups}</item>");
    }

    /// <summary>The item that tells a client a contact is no longer on the roster (RFC 6121 2.5).</summary>
    /// <param name="contact">The contact's bare JID.</param>
    /// <returns>The item's text.</returns>
    public static string Removed(string contact) => $"<item jid='{Escaped(contact)}' subscription='remove'/>";

    /// <summary>The query a roster result carries (RFC 6121 2.1.3).</summary>
    /// <param name="items">The roster's items.</param>
    /// <returns>The query's text; the empty query when no item is shown.</returns>
    public static string Query(IEnumerable<XmppRosterItem> items)
    {
        var shown = string.Concat(items.Select(Item));
        return shown.Length == 0 ? XmppStanzaText.EmptyRoster : $"<query xmlns='{XmppStanzaText.Roster}'>{shown}</query>";
    }

    /// <summary>A roster push (RFC 6121 2.1.6): an IQ set to one stream carrying one item.</summary>
    /// <param name="id">The push's <c>id</c>.</param>
    /// <param name="to">The receiving stream's full JID.</param>
    /// <param name="itemText">The item, from <see cref="Item"/> or <see cref="Removed"/>.</param>
    /// <returns>The IQ's text.</returns>
    public static string Push(string id, string to, string itemText) =>
        $"<iq type='set' to='{Escaped(to)}' id='{Escaped(id)}'><query xmlns='{XmppStanzaText.Roster}'>{itemText}</query></iq>";

    private static string Escaped(string text) => SecurityElement.Escape(text);
}
