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
completed: 2026-12-27
---
# BL-3054 — Find why an SSH key exchange with upstream curl fails now and then

## Goal

It is known why upstream curl sometimes ends an SSH key exchange with `surl` in "-8, Unable to exchange encryption keys", and `surl` no longer causes it if it is at fault.

## Context

- Seen once, on Windows, while BL-3053 repeated the conformance classes: `UpstreamCurlLogsInToSurlOverSshTests.HostKey_NotInKnownHosts_Exits60` exited 2 with that text instead of 60. Nothing in SSH had changed.
- A failure in a small share of exchanges, whatever the test, is what a value with a rare shape causes: a shared secret, public value or signature part with leading zero bytes or a set top bit, written or hashed in the wrong length. That is a suspicion, not a finding. The fault may also be in libssh2 on the client's side, or a timeout on a loaded computer.

## Acceptance criteria

- [x] The failure is reproduced and its share of runs measured, with the key exchange, host key and `surl`'s log of a failing run; or the number of exchanges run without one is written down for each key exchange and host key method the pinned Windows build offers.
- [x] Unit tests with fixed keys cover the rare shapes (leading zero bytes, top bit set) of the shared secret, both public values and the signature parts, for every key exchange and host key method, against bytes from the specifications.
- [x] If `surl` is at fault, it is fixed, with a test that failed before. If the client is, the evidence from its source is in the Notes, and the test allows exactly that case and no other.
- [x] Every production library changed was measured and reports 100% line and branch coverage and no failing member.

## Notes

**Cause: the client.** This is ADR-0062's failure (BL-251), already explained before this task was
filed: libssh2 1.11.1 on WinCNG hashes a shared secret with a zero top byte with that byte in it.
`surl` is not at fault; no behaviour of it changed. ADR-0062 Amendment 1 holds this task's counts
(51 failures in 13312 exchanges, each with a short K, plus group18's 30 of 30) and the source lines.
libssh2's fix is PR #2583, https://github.com/libssh2/libssh2/pull/2583. `-8` is
`LIBSSH2_ERROR_KEY_EXCHANGE_FAILURE`, `kex.c`'s answer to any failure of the method's
`exchange_keys`; `-5` (`LIBSSH2_ERROR_KEX_FAILURE`) is what no common algorithm gives.

A failing run: offered `diffie-hellman-group-exchange-sha256` (4096 bits) with `rsa-sha2-512`, K 511
bytes. `surl -v` notes `SSH negotiated kex diffie-hellman-group-exchange-sha256, host key
rsa-sha2-512, cipher chacha20-poly1305@openssh.com/...`, sends `SSH_MSG_KEX_DH_GEX_REPLY` and
`NEWKEYS`, then notes `SSH disconnect received: 11 Shutdown`; curl exits 2. Under the default offer
this is the method and host-key algorithm the build agrees.

Seen a second time the same day at 78ebf0390, before this change, by
`Login_CompressedSsh_NegotiatesZlibAndDownloadsTheFile("sftp")`: the same method, host-key
algorithm and message sequence. `surl`'s log does not show K, so that its K was short is inferred
from the measurements, not seen.

Exchanges per host-key method the build offers: `rsa-sha2-512` 11264 (+30 group18), `rsa-sha2-256`
1024, `ssh-rsa` 1024. The `-cert-v01` forms it also offers were not measured: they sign with the same
RSA code. It offers no `ssh-dss`, `ssh-ed25519` or `ecdsa-sha2-*`.

**The test.** `PinnedUpstreamCurlOverSsh`, which `UpstreamCurlLogsInToSurlOverSshTests` and the other
SSH conformance classes run curl through, runs that one failure once more. The helper is outside this
task's `touches`. The two stand-in recipe tests run curl another way and assert a single exchange:
BL-3056.

**Seams added for the fixed-key tests**, no behaviour change: `SshEcdhKeyExchange` takes an optional
source of its server key; `SshEcdsaHostKey.EncodeSignatureValues` and `SshDsaHostKey.EncodeSignature`
are the signature encodings, split out of `SignRaw`.


## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. The -8 is libssh2 1.11.1 WinCNG's defect (ADR-0062): surl is not at fault; rare shapes are tested and the SSH conformance helper reruns that one failure once
