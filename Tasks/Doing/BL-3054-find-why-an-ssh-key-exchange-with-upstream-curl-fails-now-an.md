---
id: BL-3054
title: Find why an SSH key exchange with upstream curl fails now and then
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Cryptography/Surl.Cryptography.Curve25519.UnitLibrary, Cryptography/Surl.Cryptography.Curve25519.UnitTests, Cryptography/Surl.Cryptography.Ed25519.UnitLibrary, Cryptography/Surl.Cryptography.Ed25519.UnitTests, Conformance/Surl.Conformance.UnitTests/UpstreamCurlLogsInToSurlOverSshTests.cs]
requirement: NFR-002
created: 2026-12-27
completed:
---
# BL-3054 — Find why an SSH key exchange with upstream curl fails now and then

## Goal

It is known why upstream curl sometimes ends an SSH key exchange with `surl` in "-8, Unable to exchange encryption keys", and `surl` no longer causes it if it is at fault.

## Context

- Seen once, on Windows, while BL-3053 repeated the conformance classes: `UpstreamCurlLogsInToSurlOverSshTests.HostKey_NotInKnownHosts_Exits60` exited 2 with that text instead of 60. Nothing in SSH had changed.
- A failure in a small share of exchanges, whatever the test, is what a value with a rare shape causes: a shared secret, public value or signature part with leading zero bytes or a set top bit, written or hashed in the wrong length. That is a suspicion, not a finding. The fault may also be in libssh2 on the client's side, or a timeout on a loaded computer.

## Acceptance criteria

- [ ] The failure is reproduced and its share of runs measured, with the key exchange, host key and `surl`'s log of a failing run; or the number of exchanges run without one is written down for each key exchange and host key method the pinned Windows build offers.
- [ ] Unit tests with fixed keys cover the rare shapes (leading zero bytes, top bit set) of the shared secret, both public values and the signature parts, for every key exchange and host key method, against bytes from the specifications.
- [ ] If `surl` is at fault, it is fixed, with a test that failed before. If the client is, the evidence from its source is in the Notes, and the test allows exactly that case and no other.
- [ ] Every production library changed was measured and reports 100% line and branch coverage and no failing member.

## Notes


## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
