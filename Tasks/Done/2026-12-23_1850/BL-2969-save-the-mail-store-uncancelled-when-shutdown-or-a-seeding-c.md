---
id: BL-2969
title: Save the mail store uncancelled when shutdown or a seeding caller cancels
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary, Protocols/Mail/Surl.Protocol.Smtp.UnitTests, Protocols/Mail/Surl.Protocol.Imap.UnitLibrary, Protocols/Mail/Surl.Protocol.Imap.UnitTests, Protocols/Mail/Surl.Protocol.Pop3.UnitLibrary, Protocols/Mail/Surl.Protocol.Pop3.UnitTests, Application/Surl.Composition.Stores.UnitLibrary/MailStoreRegistration.cs, Application/Surl.Composition.Stores.UnitLibrary/ComposedStores.Mail.cs, Application/Surl.Composition.Stores.UnitTests/MailStoreOperationsTests.cs, Application/Surl.Api/SurlServerMail.cs, Application/Surl.Composition.Stores.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2969 — Save the mail store uncancelled when shutdown or a seeding caller cancels

## Goal

A mail change the server took over SMTP, IMAP or POP3, or from a seeding call, is in the data directory even when shutdown or the caller cancels straight after.

## Context

The fault BL-2951 fixed for the message bus and BL-2967 for its seeding, in the mail store. `SmtpSession.cs`, `ImapSession.cs` and `Pop3Session.cs` call `MailboxStore.SaveChangesAsync` with the exchange's token, which shutdown cancels, and `MailStoreRegistration.SeedAsync` delivers the message and then saves under its caller's token. The mail stays in memory until something saves again, and nothing saves the mail store at the stop (`MailStoreRegistration.SaveAsync` does nothing). Found by reading; no test shows it yet. Save with `CancellationToken.None`; what each server answers when a write fails stays as it is.

## Acceptance criteria

- [x] For each of SMTP, IMAP, POP3 and the seeding call, a unit test with no network cancels the exchange or call once the change is made, reloads the mail store from its files and finds the change.

## Notes

- Proved by failing tests first: `SmtpCancelledSaveTests`, `ImapCancelledSaveTests` (APPEND, CREATE, STORE, FETCH, COPY, MOVE, EXPUNGE, CLOSE), `Pop3CancelledSaveTests`, `MailStoreOperationsTests.Seed_WithACancelledToken_...`. All save with `CancellationToken.None` now.
- Same fault found in IMAP `FETCH` of several messages: a write between messages that failed or was cancelled ended the session before the `\Seen` flags were saved. They are saved before the write's exception is thrown on.
- Every other store change is followed by a save before the client is answered (SMTP delivery; IMAP APPEND, CREATE, DELETE, RENAME, STORE, COPY, MOVE, EXPUNGE, CLOSE; POP3 QUIT). A dropped connection expunges and deletes nothing (RFC 1939 section 6, RFC 3501 section 6.4.2).
- Other stores: the bus saves already pass no cancellable token; `ObjectMetadataIndex` writes its index with the request's token after changing memory (filed as BL-2971).
- Coverage 100% line and branch: Smtp, Imap, Pop3, Composition.Stores, Api.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. SMTP, IMAP, POP3 and mail seeding save the mail store even when shutdown or the caller cancels after the change.
