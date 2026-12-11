---
id: BL-2607
title: Make TlsClientLdapDirectoryConnectorTests' nothing-listening test independent of a freed port
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.UnitTests/TlsClientLdapDirectoryConnectorTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2607 — Make TlsClientLdapDirectoryConnectorTests' nothing-listening test independent of a freed port

## Goal

`TlsClientLdapDirectoryConnectorTests.ConnectAsync_NothingListening_IsAnIOException` fails the connection deterministically, never by connecting to a loopback port it has just freed.

## Context

The 2026-12-11 Foundation coverage audit hit this flake. The test (`Application/Surl.Composition.UnitTests/TlsClientLdapDirectoryConnectorTests.cs:38-45`) starts a listener, stops it, then connects to the freed port. If another process binds that port in between, which happens on a busy machine with many test hosts, the connect succeeds and the test fails. That broke one `Measure-CodeQuality.ps1 -Library Surl.Core.UnitLibrary` run, and it can break any fast run that includes Composition's tests.

Fix it in the test, not the connector. Options:
- an injected connector seam that throws `SocketException`, if the connector already takes one;
- a port that cannot be listening;
- a listener kept bound but never accepting, if that gives the same `IOException` path.

Read `TlsClientLdapDirectoryConnector` first, and use the seam it offers. The test must stay platform-neutral (Windows, Linux, macOS) and stay a fast test.

## Acceptance criteria

- [x] The test no longer connects to a port it freed. Its comment says how the failure is made certain.
- [x] It still asserts the same `IOException` outcome, and `Surl.Composition.UnitTests` passes.
- [x] Coverage of the library under test is unchanged: `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Test now binds a loopback socket it never listens on, so the port stays held and the connect is refused on every platform; coverage 0 failing members; fast tests green.
