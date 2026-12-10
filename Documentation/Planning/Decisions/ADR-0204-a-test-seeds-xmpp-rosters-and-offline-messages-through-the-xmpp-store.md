# ADR-0204 — A test seeds XMPP rosters and offline messages through the `xmpp` store

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2541, from the
  stand-in fitness audit's gap G5 (XMPP has no store). Builds on the stand-in principles of 2026-11-05 and secure by
  default.
- **Builds on:** [ADR-0114](ADR-0114-how-the-xmpp-server-answers-xmpp-and-xmpps.md) decision 5 (stanza routing),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decisions 3 to 5,
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (stores and their generic
  operations), [ADR-0201](ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md) (the pattern followed).
- **Judged by:** RFC 6120, RFC 6121 section 2.1 (rosters) and 8.5.2.2.2 (offline handling), XEP-0160 and XEP-0203
  (ADR-0083: an extended server is judged by its specification, never by the Curl port).

## Context

Read from source on 2026-12-10:

- `ExtendedProtocolServers` built the XMPP server from options alone. `XmppStanzaRouter` answered a roster `get` with an
  empty query ("there are no rosters"), dropped directed presence, and answered a message to a bare JID with no available
  stream `service-unavailable` whether or not the account existed, so a test could neither give an account contacts nor
  have a message wait for an account that was away.
- The message bus does not fit: XMPP messages are addressed to a JID and delivered into a stream, not published to a topic
  or queued for a consumer, and a roster is per-account state, not a message.

## Decision

1. **A new store, `xmpp`, not the bus.** `XmppAccountBook` (in `Surl.Extended.Protocol.Xmpp.UnitLibrary`, thread-safe, one per
   server instance, no static state) holds each account's roster and offline messages. `XmppAccountStoreRegistration` in
   `Surl.Composition` joins it to the registry as the `xmpp` store (a `StoreName`, not a `StoreKind` member), held by an
   instance that serves `xmpp` or `xmpps`, beside the `routes` store. Being a store it is seedable at start, resettable,
   snapshottable and restorable, observable, and reached by `--seed`, `Surl.Api`, the control endpoint and `surl-mcp` with no
   new option and no new host code.
2. **Operations.** `add_roster_item` (seed: `account`, `contact`, optional `name`, `subscription` and `groups`, one per
   line), `add_offline_message` (seed: `account`, `from`, `body`, optional `type`, `subject`, `stamp`), `list_roster_items`
   and `list_offline_messages` (list). A value the book cannot hold (an account that is not a bare JID with a localpart, a
   contact with a resource, a subscription other than `none`, `to`, `from`, `both`, a type other than `chat` or `normal`, an
   empty group, text over 65536 characters, more than 1000 accounts, 1000 roster items per account or 100 offline messages
   per account, an unreadable stamp) is the store's own refusal with the cause. The configuration only grows.
3. **Roster.** A roster `get` for one's own account (RFC 6121 2.1.3) is answered with the account's items in the order added
   (`jid`, `name`, `subscription`, one `group` element each); with none, the empty query as before. An item for a contact
   already on the roster replaces it in place (2.1.2: one item per JID). `subscription` defaults to `none` (2.1.2.5). A roster
   `set` from a client, roster pushes, `ver` and subscription presence are not served yet.
4. **Offline messages.** A held message is delivered to a stream of the account that sends available presence with priority
   0 or more (XEP-0160 section 2: the account is not available until it does), oldest first, each as
   `<message ...><body/>...<delay xmlns='urn:xmpp:delay' from='<domain>' stamp='...'/></message>` (XEP-0203), and is then gone.
   A negative priority keeps them. A normal or chat message to the bare JID of an account that is in the book (it has a roster
   item or an offline message) and has no available stream with priority 0 or more is held (RFC 6121 8.5.2.2.2 allows it)
   instead of being answered `service-unavailable`; to an account not in the book, to a full JID, or when the account is
   full, the answer is as before. `headline` is still dropped. The book never makes an account exist by itself, so a test that
   seeds nothing sees no change.
5. **Time and identifiers.** The held message's stamp is the injected `TimeProvider`'s now unless the seed gives one; message
   IDs are `offline-<n>` in the order held, counted from 1 again by a reset. No randomness.
6. **Events.** Seeds publish `StoreChangedEvent` (`xmpp`, `Seeded`, `<account> roster <contact>` or `<account> <id>`); a live
   message held publishes `Enqueued` with the sender's exchange ID; a delivery publishes `Delivered` per message with the
   receiving stream's exchange ID; reset and restore publish `Reset` and `Restored`.
7. **Reset, snapshot, restore.** Reset forgets every account (there is no `keep_on_reset`: the book is empty at start unless
   `--seed` filled it, and a test seeds again); snapshot copies the book and its message counter, its size the roster contacts
   and message stanzas in bytes; restore puts it back.
8. **Off unless asked.** An empty book changes nothing: rosters empty, messages answered as before.

## Consequences

- Not built in this decision, to be filed when asked for: a client's roster `set` and `remove` with pushes, roster
  versioning, subscription presence and directed presence routing by roster, vCards, MAM archives, removing one item.
- Cross-protocol: a test seeds a roster over `--seed`, `Surl.Api` or the control endpoint and reads what the XMPP client
  sent while the account was away back through `list_offline_messages`.

## Amendment 2026-12-10 (BL-2567): a client sets its own roster and presence follows the roster

- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10. Judged by RFC 6121
  sections 2 and 3 (ADR-0083). This replaces decision 3's "not served yet" for the client's roster `set`, roster
  pushes and subscription presence, and the first bullet of Consequences for those.

1. **Roster set (2.3).** An IQ `set` of one roster `item` from a stream, to nobody or its own bare JID, adds the item or
   replaces its `name` and groups in place (the subscription and pending state are the server's, never the client's, 2.3.3).
   `subscription='remove'` deletes it (2.5), and a contact that was `to` or `both` gets `unsubscribe`, one that was
   `from` or `both` gets `unsubscribed`. The answer is an empty result. Refusals: more than one item, no item or no `jid`
   `bad-request` (modify); a `jid` that is not a bare JID `jid-malformed` (modify); an empty group or text over 65536
   characters `not-acceptable` (modify); a contact not on the roster to remove `item-not-found` (cancel); a roster full
   (1000 items, 1000 accounts) `resource-constraint` (wait); another account's roster `forbidden` (cancel).
2. **Roster push (2.1.6).** Each stream that has asked for its roster (a roster `get`) is the account's interested
   stream. A change to an item shown to clients (including the requester's own) is pushed to every interested stream
   of the account as an IQ `set` with id `roster-push-<n>` (a counter per server instance), before the requester's result.
3. **Subscription (section 3).** The store's `XmppRosterItem` gains `PendingOut` (`ask='subscribe'`) and `PendingIn`,
   defaulting false, so the seeds and `list_roster_items` are unchanged. `subscribe` marks both sides pending and is
   delivered, stamped with both bare JIDs, to the addressee's available streams; with none it waits as `PendingIn` and is
   delivered when a stream of the addressee first sends available presence. A contact that only asked is not a roster
   item (3.1.3) and is not shown or pushed until approved. `subscribed` needs the approver's pending request (else it is
   dropped and noted) and moves the approver to `from`/`both` and the requester to `to`/`both`; `unsubscribe` and
   `unsubscribed` take the matching direction away and clear pending state, leaving no item behind for a request that
   only asked. Each changed shown item is pushed and each stanza delivered to the addressee's available streams.
4. **Presence by the roster.** Undirected available and unavailable presence is delivered to the available streams of
   contacts whose item is `from` or `both` (4.2.2, 4.5.2); a stream's first available presence is also shown the last
   presence of the available streams of the contacts it is subscribed to (`to` or `both`) and its waiting requests.
   Directed available and unavailable presence goes to the addressed full JID's stream or to the available streams of the
   bare JID, whatever the roster says (4.6); undirected or directed probes and errors, and a subscription to the server
   or to oneself, are dropped as before. "Available" for presence means a stream that sent presence and has not gone
   unavailable.
5. **Events, reset, snapshot.** A live roster change publishes `StoreChangedEvent` `Written` (or `Deleted` for a removal)
   named `<account> roster <contact>` with the stream's exchange ID. Reset, snapshot and restore copy pending flags with
   the items (the roster is part of the book). Stream state (interest in pushes, last presence) is not store state.
6. **Still not served:** roster versioning (`ver`), presence probes, the presence a server sends on approval (3.1.5) or
   cancellation (3.2.2), delivery of a subscription answer to an account with no available stream, vCards, MAM.
