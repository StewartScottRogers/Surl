namespace Surl.Extended.Protocol.Xmpp;

/// <summary>What <see cref="XmppAccountBook"/> did to one roster item for a live exchange.</summary>
/// <param name="Before">The item held before, or <see langword="null"/> for none.</param>
/// <param name="After">The item held now, or <see langword="null"/> for none.</param>
/// <param name="Refused">The book was full (accounts or items) and nothing changed.</param>
internal sealed record RosterChange(XmppRosterItem? Before, XmppRosterItem? After, bool Refused);
