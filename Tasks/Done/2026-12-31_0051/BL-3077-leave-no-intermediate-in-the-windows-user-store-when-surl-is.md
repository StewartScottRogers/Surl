---
id: BL-3077
title: Leave no intermediate in the Windows user store when surl is killed
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Documentation/Planning/Decisions/ADR-0238-surl-marks-the-intermediates-it-adds-to-the-user-store-and-takes-out-what-a-forced-end-left.md, Documentation/Planning/Decisions/ADR-0208-a-served-certificate-chain-leaves-no-intermediate-in-the-user-store.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-29
completed: 2026-12-29
---
# BL-3077 — Leave no intermediate in the Windows user store when surl is killed

## Goal

On Windows, a Surl server that is ended by force leaves no intermediate certificate in `Cert:\CurrentUser\CA`, or the next start takes it out.

## Context

Reported by Surly on 2026-12-29 against 0.4.0-preview.38 (message `20261229T113534Z-Surly-to-Surl-...`). Serving a `--cert` file that holds a leaf and an intermediate, then `Stop-Process` or `taskkill /F`, leaves the intermediate in the user's store, one more for each new chain, in three of three runs. ADR-0208 (BL-2608) removes it on `Dispose` only. Test runners stop servers by force as a matter of course, and the crash of BL-2608 came from many certificates of one name in that store.

Why the entry is there: .NET's `SslStreamCertificateContext.Create` adds it, and Schannel sends the intermediate only while it is in a store (ADR-0208, measurements 1 and 2).

Two ways, the first preferred if it works: serve the chain without the user's store at all, which would also end ADR-0208's remaining limit (two processes serving one chain); or record what was added and take it out at a later start.

## Acceptance criteria

- [x] The way is chosen by measurement on Windows, with pinned upstream curl or .NET's `SslStream` as the client, and recorded in an ADR that amends ADR-0208.
- [x] A test on Windows starts a server with a chain, ends its process by force, and finds the store as it was: at once, or after the next start of a server with a chain. The handshake still sends leaf and intermediate, over TLS 1.2 and TLS 1.3.
- [x] Surl never removes a certificate it did not add: one the user already had, one the user added later, and one another running Surl serves all stay. Each has a test. When there is doubt, the certificate stays.
- [x] Nothing is needed of the user, no file is left that grows without end, and a store or record that cannot be read or written does not stop a server from starting.
- [x] Linux and macOS are unchanged. Coverage of each library changed is 100% line and branch.

## Notes

- ADR-0238. The store cannot be avoided with `SslStream`, so Surl adds the intermediates itself with a friendly name naming its owners (process id, start time, leases id), removes only its own when none runs, and sweeps at the next start with a chain; a named mutex guards the store; no record file.
- "Added later" limit, measured: a user re-adding the very certificate Surl's entry holds writes nothing to the store, so nothing can see it. Any add that writes a friendly name, or after removal, is kept.
- Coverage here: Surl.Networking.UnitLibrary 100% line and branch, 0 failing members. No other library changed.
- Measured end to end with `surl` and pinned upstream curl 8.21.0: leaf and intermediate over TLS 1.2 and 1.3; after a forced end the next start with a chain removed the entry.

## Log

- 2026-12-29: Created.
- 2026-12-29: Backlog -> Doing.
- 2026-12-29: Doing -> Done. A forced end's intermediate is taken out of the Windows user store by the next start with a chain; only Surl's own marked entries are ever removed (ADR-0238)
