---
id: BL-2268
title: End an LDAP exchange cancelled during its StartTLS handshake with nothing more written
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2231]
touches: [Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary, Protocols/Messaging/Surl.Protocol.Ldap.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2268 — End an LDAP exchange cancelled during its StartTLS handshake with nothing more written

## Goal

An LDAP exchange the engine cancels for its idle timeout or maximum duration while the `StartTLS` handshake runs ends with nothing more written and no exception.

## Context

Seen by reading the code in BL-2231 (nothing was run against a socket). `LdapSession.RunAsync` answers a limit cancellation with the Notice of Disconnection, also when it arrives during `UpgradeToTlsWithinTheHeadTimeoutAsync`. A cancelled handshake leaves a `StreamConnection` unusable: every later call throws `IOException` (`Foundation/Surl.Networking.UnitLibrary/StreamConnection.cs`, `UpgradeToTlsAsync` docs), and `SendNoticeOfDisconnectionAsync` catches only `OperationCanceledException`, so the `IOException` would leave `ServeAsync`. Shutdown during the handshake already ends with the cancellation and no farewell; keep that. Start with a failing test whose connection refuses writes after a cancelled upgrade.

Stand-in: a test that sets a short maximum duration sees the exchange end cleanly and read why in the exchange log. No new store, event or fault.

## Acceptance criteria

- [x] A test cancels the exchange for a limit during a stalled `StartTLS` handshake, over a connection that throws `IOException` on writes after a cancelled upgrade, and shows `ServeAsync` returning without throwing, nothing written after the success response and `Abort` not called.
- [x] The exchange log notes that the limit ended the exchange during the handshake.
- [x] The existing shutdown-during-handshake test passes unchanged.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ldap.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs of `LdapProtocolServer` and the project's `CLAUDE.md` say how such an exchange ends.

## Notes

The handshake catch notes and rethrows; RunAsync skips the notice via a flag, so shutdown behaviour is unchanged.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. A limit cancelling the exchange during StartTLS now ends it with nothing written, no exception, and a log note
