namespace Surl.Extended.Protocol.Xmpp;

/// <summary>
/// A message held for an account until one of its streams becomes available (RFC 6121 section 8.5.2.2.2;
/// XEP-0160), as <see cref="XmppAccountBook"/> holds it.
/// </summary>
/// <param name="Id">The message's ID in the book, <c>offline-1</c> and on, in the order held.</param>
/// <param name="Account">The bare JID of the account the message waits for, lower-cased.</param>
/// <param name="From">The JID the message came from, as it will be delivered.</param>
/// <param name="Type">The message <c>type</c>: <c>normal</c> or <c>chat</c>.</param>
/// <param name="Body">The message's <c>body</c> text, or the empty string.</param>
/// <param name="Stamp">When it was held, the <c>stamp</c> of its XEP-0203 delay.</param>
/// <param name="Stanza">The stanza text delivered: the message with its delay element.</param>
public sealed record XmppOfflineMessage(string Id, string Account, string From, string Type, string Body, DateTimeOffset Stamp, string Stanza);
