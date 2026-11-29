---
id: BL-2199
title: Bound the write of the Azure Storage too-large answers that follow a body read whole
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2196]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed:
---
# BL-2199 — Bound the write of the Azure Storage too-large answers that follow a body read whole

## Goal

An Azure Storage `413 RequestBodyTooLarge` that follows a body read whole is written within one second on the exchange's `TimeProvider`, keeping today's bytes and keep-alive behaviour.

## Context

Filed while working BL-2178 (2026-11-28). `AzureReply.Error` marks a `RequestBodyTooLarge` a refusal only when the request's body was left unread. Three cases read the body whole first and keep an HTTP/1.1 connection open: Put Block List writing a blob past `--max-filesize`, a Put Block whose bytes with the staged blocks pass it, and a Data Lake append whose end passes it. Use the opt-in BL-2196 adds to `HttpAnswer` in `Surl.HttpServing`. BL-2196's criteria do not name an answer that closes because the client sent `Connection: close`; if its opt-in leaves that write unbounded, file a follow-up. Tests are in `AzureTooLargeWriteDeadlineTests`; update this library's `CLAUDE.md`, which says these have no deadline. Stand-in: a test with a stalled client sees the exchange end at the deadline; nothing new to seed, reset or publish.

## Acceptance criteria

- [ ] Tests with a connection whose write never completes show each of the three cases ends the exchange once one second has passed on a fake `TimeProvider`, and not before, without aborting the connection, with an exchange-log note that the deadline passed.
- [ ] The keep-open tests in `AzureTooLargeWriteDeadlineTests` still pass: same status, no `Connection` field.
- [ ] `dotnet build Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Renumbered from BL-2197, which another lane took too. Now depends on BL-2196; BL-2198 duplicated it.
- 2026-11-28: Backlog -> Doing.
