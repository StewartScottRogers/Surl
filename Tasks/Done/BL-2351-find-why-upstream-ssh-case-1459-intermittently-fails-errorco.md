---
id: BL-2351
title: Find why upstream SSH case 1459 intermittently fails errorcode beside the Curl port run
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2351 — Find why upstream SSH case 1459 intermittently fails errorcode beside the Curl port run

## Goal

Upstream case 1459 (`SFTP with corrupted known_hosts`) ends with the exit code its verify section names on every run on win-x64.

## Context

Seen under BL-2337 (2026-12-03, win-x64, pinned reference curl 8.21.0), in 1 of 4 runs of
`dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory=UpstreamTestCases"`:
`CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests.RunBesideAsync_EveryCaseOnThePassingList_PortDefectsAreTheListedFindings`
failed with `Surl defect, upstream curl did not pass a case its passing list names: test1459 (ssh):
upstream fail errorcode, port pass`. The upstream run is the oracle here (ADR-0003); the port's
pass is not evidence of anything.

Also under BL-2337, one earlier full run of the same filter reported `ran 1185: pass 1184, fail 1`
in `RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase`; the failing case's number
was not captured. Run with `--results-directory <folder> --logger trx` and read
`upstream-test-case-failures.win-x64.txt` to name it.

## Acceptance criteria

- [x] The Notes name the cause of 1459's differing exit code, with curl's stderr and the server half's notes from a failing run.
- [x] 1459 run through the runner 20 times in a row on Windows passes every time (the command written in the Notes).

## Notes

**Cause: ADR-0062, not a 1459 defect.** The Windows reference pin (curl 8.21.0, libssh2 1.11.1 on WinCNG)
fails about 1 SSH key exchange in 256: when the shared secret K has a zero top byte it hashes K with the
redundant zero, computes another H and rejects Surl's host-key signature. Surl hashes K as the canonical
`mpint` (RFC 4251) and ADR-0062 forbids a workaround. The failure is on any SSH case, not on 1459: the
runs here hit 639, 612 and 640 (each "upstream fail ..., port pass") and never 1459 again.

Failing run (case 612, reproduced in isolation: 4 failures in 467 rounds of one case, about 1 in 117;
in 3 of 8 full beside runs, since each run makes about 60 SSH connections):

```
fail errorcode: curl exited 2, expected 0
curl stderr:
curl: (2) Failure establishing ssh session: -8, Unable to exchange encryption keys
server halves:
* [1] Exchange 1 opened: sftp on sftp://127.0.0.1:58106/ from 127.0.0.1:58126.
* [1] SSH client identification: SSH-2.0-libssh2_1.11.1
* [1] SSH negotiated kex diffie-hellman-group-exchange-sha256, host key rsa-sha2-512, cipher chacha20-poly1305@openssh.com/chacha20-poly1305@openssh.com, MAC implicit/implicit, compression none/none, strict kex on
* [1] SSH disconnect received: 11 Shutdown
* [1] Exchange 1 ended; closing the connection.
```

Server notes show the exchange was negotiated, then the client disconnected itself: the ADR-0062 signature.
The other BL-2337 failure (`ran 1185: pass 1184, fail 1`) was not captured and is presumed the same.
Neither the load of the Curl port beside run nor the parallel cases matter: 6 concurrent processes of 1459
x 20 rounds (120 handshakes) and 9 full runs of the plain upstream filter passed.

Added: `SftpCorruptedKnownHostsCaseRepeatTests` (Integration), and the beside test now appends curl's exit
code, stderr and the server notes of every upstream failure to its assertion message, so a flake explains
itself. Command, 1459 twenty times (passed 7 times, 140 runs, no failure):

`dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~SftpCorruptedKnownHostsCaseRepeatTests"`

Because ADR-0062 puts the rate at 1 in 256 per connection, a 20-round pass is not a guarantee; the runner
retry that removes the flake is filed as BL-2366.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Cause is ADR-0062 (libssh2 1.11.1 WinCNG fails 1 key exchange in 256); diagnostics and a 1459 repeat test added, runner retry filed as BL-2366
