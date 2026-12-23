---
id: BL-2979
title: Say why a TLS handshake failed in the server log again
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-23
completed:
---
# BL-2979 — Say why a TLS handshake failed in the server log again

## Goal

When a TLS handshake fails, the server log names the cause: no shared SRP suite, no client certificate, a rejected client certificate, or whatever else ended it.

## Context

Reported by the Surly cookbook's test run: https://github.com/StewartScottRogers/Surly/blob/verify-run/surl-28-curl-29/Documentation/Bug-Reports/2026-12-22T1225-Surl-bug-report.md. It worked in v0.1.18 (5d6d81c42) and is broken in v0.4.0-preview.28 and preview.29, on Linux, Windows and macOS. Four published recipes fail on it: `https-log-in-with-tls-srp`, `https-require-a-client-certificate`, and the `-in-csharp` form of each.

Every failure is logged as `TLS handshake failed: The TLS handshake failed.` Cause: 9f521b640 (BL-2595, ADR-0207 Amendment 2) made `ServerTlsHandshake` throw a fixed message with the cause as `InnerException`, and `ServingEngine` logs only `failure.Message`, in `CompleteImplicitHandshakeAsync` and in the note for a server's own upgrade (the `TlsHandshakeException` arm near line 500). The FTP data connection note and the XMPP STARTTLS note repeat themselves in the same way. The hand-built TLS 1.3 path, used where `SslStream` has no TLS 1.3 server (macOS), says only `The TLS 1.3 handshake failed.`

Repro: `surl --tlsuser device --tlspassword s3cret --allow-anonymous --log-file srp.log https://127.0.0.1:8443/`, then a pinned upstream curl with `-sk https://127.0.0.1:8443/` (exit 35), then read srp.log.

The rule BL-2595 enforces stays: no exception text in a byte sent to a peer (NFR-019, `PeerDisclosureSourceScanTests`). The log is the operator's.

## Acceptance criteria

- [ ] A client that offers no SRP suite is logged as `TLS handshake failed: The ClientHello offers no SRP suite the server can serve.`
- [ ] With `--cacert`, a client that sends no certificate and one whose certificate is not trusted are each logged on a line starting `TLS handshake failed: The remote certificate was rejected`, and the two can be told apart, on the `SslStream` path and on the hand-built TLS 1.3 path.
- [ ] A failure of any other cause no longer repeats itself: the line says what is known of the cause.
- [ ] The FTP data connection, XMPP STARTTLS and every other note made from a failed handshake give the same reason, found by searching all uses of `TlsHandshakeException`.
- [ ] Nothing new reaches the peer: `PeerDisclosureSourceScanTests` passes with no `KnownHits` row added, and a test shows the reason is absent from the bytes sent.
- [ ] Tests run real handshakes for the three named causes, and fail without the fix. The tests that asserted the repeated text are updated.
- [ ] The repro is run against a built `surl` with a pinned upstream curl and its log lines are in the Notes.
- [ ] ADR-0207 has an amendment, and the documents that quote this note are true of it. Coverage of each changed library stays at 100%.

## Notes

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
