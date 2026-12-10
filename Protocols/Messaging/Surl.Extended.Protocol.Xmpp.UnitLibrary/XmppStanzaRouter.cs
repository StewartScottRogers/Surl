using System.Globalization;
using System.Xml.Linq;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp;

/// <summary>
/// The stanzas of a bound stream (RFC 6120 sections 8 and 10; RFC 6121 sections 4.7 and 8.5;
/// XEP-0030; XEP-0199; ADR-0114 decision 5). A <c>from</c> that is neither the stream's full nor
/// its bare JID ends the stream with <c>invalid-from</c>; every routed stanza carries the full
/// JID as <c>from</c>. A <c>to</c> that is not a JID is <c>jid-malformed</c>, one on a domain not
/// served <c>remote-server-not-found</c>, and none means the sender's own bare JID.
/// </summary>
/// <remarks>
/// <para>
/// Messages go to a bound full JID's stream; to a bare JID, or an unbound full one, <c>normal</c>
/// and <c>chat</c> (and an unknown type) go to every available stream of the account with a
/// non-negative priority, and with none are <c>service-unavailable</c> whether or not the account
/// exists; <c>headline</c> with none is dropped, <c>groupchat</c> is <c>service-unavailable</c>, and
/// <c>error</c> is never answered. To a served domain, <c>normal</c> and <c>chat</c> are
/// <c>service-unavailable</c>, the rest dropped.
/// </para>
/// <para>
/// Undirected presence sets the stream's priority (-128 to 127, else <c>bad-request</c>), and
/// <c>unavailable</c> takes it out of bare-JID delivery; directed presence is dropped.
/// </para>
/// <para>
/// An IQ <c>get</c> or <c>set</c> needs exactly one child, else <c>bad-request</c>. To a bound
/// full JID it is delivered, and the reply routed back; otherwise the server answers: a second
/// bind is <c>not-allowed</c>, the legacy session an empty result, a served domain's disco#info,
/// disco#items and ping, an account's disco#info and disco#items, and one's own empty roster; a
/// disco <c>node</c> is <c>item-not-found</c>; anything else <c>service-unavailable</c>. An IQ
/// <c>result</c> or <c>error</c> to anything but a bound full JID is dropped.
/// </para>
/// </remarks>
/// <param name="session">The stream's own bound session.</param>
/// <param name="registry">The server's bound streams.</param>
/// <param name="domains">The domains served, normalized.</param>
/// <param name="context">The exchange: its log.</param>
/// <param name="write">Writes text to the stream's own client.</param>
/// <param name="connection">The stream's connection, which a drop fault rule aborts.</param>
internal sealed class XmppStanzaRouter(
    XmppBoundSession session, XmppSessionRegistry registry, IReadOnlyList<string> domains, ExchangeContext context, Func<string, Task> write, IConnection connection)
{
    private const string Cancel = "cancel";

    private const string Modify = "modify";

    private const string ServiceUnavailable = "service-unavailable";

    private static readonly XNamespace Client = XmppNamespaces.Client;

    private static readonly XName BindRequest = XNamespace.Get(XmppNamespaces.Bind) + "bind";

    private static readonly XName SessionRequest = XNamespace.Get(XmppNamespaces.Session) + "session";

    private static readonly XName PingRequest = XNamespace.Get(XmppStanzaText.Ping) + "ping";

    private static readonly XName RosterQuery = XNamespace.Get(XmppStanzaText.Roster) + "query";

    private static readonly IqAnswer Unavailable = new(string.Empty, ServiceUnavailable);

    private static readonly IqAnswer EmptyResult = new(string.Empty, null);

    private readonly XmppJid ownBareJid = XmppJid.Parse(session.BareJid)!;

    private readonly XmppRosterRouting roster = new(registry, context);

    /// <summary>
    /// Answers or routes one stanza (<c>message</c>, <c>presence</c> or <c>iq</c> in <c>jabber:client</c>).
    /// </summary>
    /// <param name="stanza">The stanza.</param>
    /// <returns>A task that completes once the answer, if any, is written and any delivery made.</returns>
    /// <exception cref="XmppStreamErrorException">The stanza ends the stream (<c>invalid-xml</c> or <c>invalid-from</c>).</exception>
    public async Task AnswerAsync(XElement stanza)
    {
        var id = stanza.Name.LocalName == "iq" ? XmppResourceBinding.RequireIqShape(stanza) : null;
        RequireOwnFrom(stanza);
        var to = (string?)stanza.Attribute("to");
        if (await XmppStanzaFaults.FindAsync(context, connection, ownBareJid.Localpart!, stanza.Name.LocalName, to) is { } fault)
        {
            await ApplyFaultAsync(stanza, fault);
            return;
        }

        await RouteAsync(stanza, to, id);
    }

    // BL-1063: a drop already aborted the connection; an error rule answers the stanza with its condition.
    private Task ApplyFaultAsync(XElement stanza, FaultRule fault)
    {
        if (fault.Kind == FaultKind.Drop)
        {
            return Task.CompletedTask;
        }

        return ReplyErrorAsync(stanza, XmppStanzaFaults.TypeOf(fault.Reply)!, fault.Reply!);
    }

    private Task RouteAsync(XElement stanza, string? to, string? id)
    {
        var target = to is null ? ownBareJid : XmppJid.Parse(to);
        if (target is null)
        {
            return ReplyErrorAsync(stanza, Modify, "jid-malformed");
        }

        if (!domains.Contains(target.Domain))
        {
            return ReplyErrorAsync(stanza, Cancel, "remote-server-not-found");
        }

        return stanza.Name.LocalName switch
        {
            "message" => RouteMessageAsync(stanza, target),
            "presence" => AnswerPresenceAsync(stanza, to is null ? null : target),
            _ => AnswerIqAsync(stanza, target, id!),
        };
    }

    // RFC 6120 8.1.2.1: the client may name its full or bare JID, nothing else (4.9.3.9).
    private void RequireOwnFrom(XElement stanza)
    {
        var from = (string?)stanza.Attribute("from");
        if (from is null)
        {
            return;
        }

        var jid = XmppJid.Parse(from);
        if (jid is null || !jid.HasBare(session.BareJid) || (jid.Resource is not null && jid.Resource != session.Resource))
        {
            throw new XmppStreamErrorException(XmppStreamErrors.InvalidFrom, $"A stanza named the from {from}, which is not the stream's JID");
        }
    }

    // RFC 6121 8.5.
    private Task RouteMessageAsync(XElement message, XmppJid target)
    {
        var type = (string?)message.Attribute("type") ?? "normal";
        if (target.Localpart is null)
        {
            return type is "headline" or "groupchat" or "error"
                ? DropAsync(message, "it was addressed to the server")
                : ReplyErrorAsync(message, Cancel, ServiceUnavailable);
        }

        if (registry.Bound(target) is { } bound)
        {
            return Deliver(message, [bound]);
        }

        if (type is "groupchat" or "error")
        {
            return ReplyErrorAsync(message, Cancel, ServiceUnavailable);
        }

        var recipients = registry.AvailableWithNonNegativePriority(target);
        if (recipients.Count > 0)
        {
            return Deliver(message, recipients);
        }

        if (type == "headline")
        {
            return DropAsync(message, "no stream of the account is available");
        }

        return IsHeldOffline(message, target) ? Task.CompletedTask : ReplyErrorAsync(message, Cancel, ServiceUnavailable);
    }

    // RFC 6121 8.5.2.2.2 and XEP-0160: a normal or chat message to the bare JID of an account in the book waits for it.
    private bool IsHeldOffline(XElement message, XmppJid target)
    {
        if (target.Resource is not null || !registry.Book.TryHold(target, Routed(message), context.ExchangeId))
        {
            return false;
        }

        context.Log.Note($"A message from {session.FullJid} was held for {target.Bare}, which has no available stream.");
        return true;
    }

    private XElement Routed(XElement message) => XElement.Parse(XmppStanzaText.Routed(message, session.FullJid));

    // RFC 6121 4.7.2.3, 4.5.1 and section 3; a target is set for directed presence.
    private Task AnswerPresenceAsync(XElement presence, XmppJid? target)
    {
        var type = (string?)presence.Attribute("type");
        if (target is not null)
        {
            return AnswerDirectedPresence(presence, type, target);
        }

        if (type is not (null or "unavailable"))
        {
            return DropAsync(presence, "only available and unavailable presence is undirected");
        }

        if (type is not null)
        {
            registry.SetPresence(session, isAvailable: false, session.Priority);
            roster.Broadcast(session, XmppStanzaText.Routed(presence, session.FullJid));
            context.Log.Note($"{session.FullJid} is unavailable.");
            return Task.CompletedTask;
        }

        var priority = Priority(presence);
        if (priority is null)
        {
            return ReplyErrorAsync(presence, Modify, "bad-request");
        }

        var isFirst = session.Presence is null;
        var routed = XmppStanzaText.Routed(presence, session.FullJid);
        registry.SetPresence(session, isAvailable: true, priority.Value, routed);
        roster.Broadcast(session, routed);
        context.Log.Note($"{session.FullJid} is available at priority {priority.Value}.");
        if (isFirst)
        {
            roster.Greet(session);
        }

        DeliverOffline(priority.Value);
        return Task.CompletedTask;
    }

    // RFC 6121 3.1 to 3.4 for the four subscription types, 4.6 for presence sent to one contact; anything else is dropped.
    private Task AnswerDirectedPresence(XElement presence, string? type, XmppJid target)
    {
        if (type is "subscribe" or "subscribed" or "unsubscribe" or "unsubscribed")
        {
            if (target.Localpart is null || target.HasBare(session.BareJid))
            {
                return DropAsync(presence, "a subscription needs another account to be addressed");
            }

            roster.Subscription(type, session.BareJid, target.Bare, presence);
            return Task.CompletedTask;
        }

        if (type is not (null or "unavailable"))
        {
            return DropAsync(presence, "only available, unavailable and subscription presence is directed");
        }

        var recipients = target.Resource is null
            ? registry.PresentStreams(target.Bare)
            : registry.Bound(target) is { Presence: not null } bound ? [bound] : [];
        return recipients.Count == 0 ? DropAsync(presence, $"{target.Bare} has no stream to show it to") : Deliver(presence, recipients);
    }

    // XEP-0160 2: the messages held for the account go to a stream that becomes available with a priority of 0 or more.
    private void DeliverOffline(int priority)
    {
        if (priority < 0)
        {
            return;
        }

        foreach (var held in registry.Book.TakeOffline(session.BareJid, context.ExchangeId))
        {
            session.Deliver(held.Stanza);
            context.Log.Note($"Delivered {held.Id} from {held.From} to {session.FullJid}.");
        }
    }

    // RFC 6121 4.7.2.3: an xs:byte, 0 when absent.
    private static int? Priority(XElement presence)
    {
        var element = presence.Element(Client + "priority");
        if (element is null)
        {
            return 0;
        }

        return sbyte.TryParse(element.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var priority) ? priority : null;
    }

    // RFC 6120 8.2.3 and 10.3; RFC 6121 8.5.
    private Task AnswerIqAsync(XElement iq, XmppJid target, string id)
    {
        var bound = registry.Bound(target);
        if ((string)iq.Attribute("type")! is "result" or "error")
        {
            return bound is null ? DropAsync(iq, "an IQ reply is never answered") : Deliver(iq, [bound]);
        }

        if (iq.Elements().Count() != 1)
        {
            return ReplyErrorAsync(iq, Modify, "bad-request");
        }

        if (bound is not null)
        {
            return Deliver(iq, [bound]);
        }

        var answer = target.Resource is null ? Answer((string)iq.Attribute("type")!, iq.Elements().Single(), target) : Unavailable;
        return answer.Condition is { } condition
            ? ReplyErrorAsync(iq, answer.ErrorType, condition)
            : write(XmppStanzaText.Result(id, (string?)iq.Attribute("to"), session.FullJid, answer.Payload));
    }

    // Decision 4's second bind and legacy session wherever they are addressed, then the server's
    // answers for a domain and for an account.
    private IqAnswer Answer(string type, XElement child, XmppJid target)
    {
        if (type == "set" && child.Name == BindRequest)
        {
            context.Log.Note("A second bind arrived on a bound stream; answered not-allowed.");
            return new(string.Empty, "not-allowed");
        }

        if (type == "set" && child.Name == SessionRequest)
        {
            return EmptyResult;
        }

        return target.Localpart is null ? ServerAnswer(type, child) : AccountAnswer(type, child, target);
    }

    private static IqAnswer ServerAnswer(string type, XElement child) =>
        type == "get" && child.Name == PingRequest ? EmptyResult : Discovery(type, child, XmppStanzaText.ServerInfo);

    // RFC 6121 8.5.1 and 8.5.2.2.3: an account with no bound stream answers nothing.
    private IqAnswer AccountAnswer(string type, XElement child, XmppJid target)
    {
        if (type == "set" && child.Name == RosterQuery)
        {
            return RosterSet(child, target);
        }

        if (!registry.HasBound(target))
        {
            return Unavailable;
        }

        if (type == "get" && child.Name == RosterQuery && target.HasBare(session.BareJid))
        {
            registry.MarkRosterRequested(session);
            return new(registry.Book.RosterQuery(session.BareJid), null);
        }

        return Discovery(type, child, XmppStanzaText.AccountInfo);
    }

    // RFC 6121 2.3: a stream sets its own account's roster and no other.
    private IqAnswer RosterSet(XElement query, XmppJid target)
    {
        if (!target.HasBare(session.BareJid))
        {
            return new(string.Empty, "forbidden");
        }

        return roster.Set(session, query) is { } refusal ? new(string.Empty, refusal.Condition, refusal.Type) : EmptyResult;
    }

    // XEP-0030 3.1, 3.2 and 4.1.
    private static IqAnswer Discovery(string type, XElement child, string info)
    {
        var space = child.Name.NamespaceName;
        if (type != "get" || child.Name.LocalName != "query" || space is not (XmppStanzaText.DiscoInfo or XmppStanzaText.DiscoItems))
        {
            return Unavailable;
        }

        if (child.Attribute("node") is not null)
        {
            return new(string.Empty, "item-not-found");
        }

        return new(space == XmppStanzaText.DiscoInfo ? info : XmppStanzaText.NoItems, null);
    }

    // Delivery queues the stanza on each recipient's connection and returns: the sender never
    // waits for, or learns of, a slow or failed write (ADR-0114 decision 7).
    private Task Deliver(XElement stanza, IReadOnlyList<XmppBoundSession> recipients)
    {
        var text = XmppStanzaText.Routed(stanza, session.FullJid);
        foreach (var recipient in recipients)
        {
            recipient.Deliver(text);
            context.Log.Note($"Routed a {stanza.Name.LocalName} from {session.FullJid} to {recipient.FullJid}.");
        }

        return Task.CompletedTask;
    }

    // RFC 6120 8.3.1: a stanza of type error never gets an error back.
    private Task ReplyErrorAsync(XElement stanza, string type, string condition)
    {
        if ((string?)stanza.Attribute("type") == "error")
        {
            return DropAsync(stanza, $"it was of type error and would have been answered {condition}");
        }

        context.Log.Note($"A {stanza.Name.LocalName} from {session.FullJid} was answered {condition}.");
        return write(XmppStanzaText.Error(stanza, session.FullJid, type, condition));
    }

    private Task DropAsync(XElement stanza, string why)
    {
        context.Log.Note($"A {stanza.Name.LocalName} from {session.FullJid} was dropped: {why}.");
        return Task.CompletedTask;
    }

    // What the server answers an IQ get or set with: a result payload, or an error condition.
    private sealed record IqAnswer(string Payload, string? Condition, string ErrorType = Cancel);
}
