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
completed: 2026-12-23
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

- [x] A client that offers no SRP suite is logged as `TLS handshake failed: The ClientHello offers no SRP suite the server can serve.`
- [x] With `--cacert`, a client that sends no certificate and one whose certificate is not trusted are each logged on a line starting `TLS handshake failed: The remote certificate was rejected`, and the two can be told apart, on the `SslStream` path and on the hand-built TLS 1.3 path.
- [x] A failure of any other cause no longer repeats itself: the line says what is known of the cause.
- [x] The FTP data connection, XMPP STARTTLS and every other note made from a failed handshake give the same reason, found by searching all uses of `TlsHandshakeException`.
- [x] Nothing new reaches the peer: `PeerDisclosureSourceScanTests` passes with no `KnownHits` row added, and a test shows the reason is absent from the bytes sent.
- [x] Tests run real handshakes for the three named causes, and fail without the fix. The tests that asserted the repeated text are updated.
- [x] The repro is run against a built `surl` with a pinned upstream curl and its log lines are in the Notes.
- [x] ADR-0207 has an amendment, and the documents that quote this note are true of it. Coverage of each changed library stays at 100%.

## Notes

Design (ADR-0207 Amendment 5): `TlsHandshakeException.Message` stays fixed; the new `OperatorReason` says why and only
log calls read it (engine, FTP data connection, XMPP STARTTLS - the only notes made from a failed handshake; mail, LDAP,
NATS, AMQP 1.0 and the tunnels let the exception reach the engine). A refused client certificate is named by the
handshake's own `ClientCertificateCheck`; any other cause is the innermost exception's message, as v0.1.18 logged it.

Repro on Windows, built `surl`, 2026-12-23. `srp` = `--tlsuser device --tlspassword s3cret --allow-anonymous`; `none` and
`untrusted` = `--self-signed --cacert ca.pem --allow-anonymous`. Reference curl 8.21.0 Schannel
(`C:\Program Files\Git\mingw64\bin\curl.exe`), `-skS`: `srp` exit 35, `none` exit 56. Its Schannel back end would not
offer a client certificate (exit 58 on PEM, 35 on PKCS#12), so all three were also run with the pinned supplementary
OpenSSL 4.0.1 build (`static-curl-8.21.0-windows-x86_64`): exits 35, 56 (`certificate unknown`), 56 (`unknown ca`).
The log lines, the same from both builds for `srp` and `none`:

```
#1 * TLS handshake failed: The ClientHello offers no SRP suite the server can serve.
#1 * TLS handshake failed: The remote certificate was rejected: the client sent none.
#1 * TLS handshake failed: The remote certificate was rejected: the client's certificate is not trusted.
```

Follow-up filed: BL-2980 (accept, datagram and send-side `IOException`s lost their cause in the log too).
## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. A failed TLS handshake is logged with its reason: no SRP suite, no or untrusted client certificate, or the underlying cause.
