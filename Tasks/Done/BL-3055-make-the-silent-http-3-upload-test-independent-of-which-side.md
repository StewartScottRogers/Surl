---
id: BL-3055
title: Make the silent HTTP/3 upload test independent of which side goes idle first
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp3LimitsTests.cs]
requirement: NFR-002
created: 2026-12-27
completed: 2026-12-27
---
# BL-3055 — Make the silent HTTP/3 upload test independent of which side goes idle first

## Goal

`UpstreamCurlMeetsSurlHttp3LimitsTests.Upload_SilentPastIdleTimeout_IsDiscardedLeavingNoPartialUpload` gives the same answer every run.

## Context

- Seen while BL-3053 repeated the class on Windows: curl exited 55 (`ERR_IDLE_CLOSE`) instead of 28 in 3 of about 15 runs. The test asserts 28 on Windows only.
- The upload pauses past the idle timeout of 2 seconds. Whether curl notices its own idle timeout first, or sends again unanswered until `--max-time`, looks like a race on the client's side (RFC 9000, section 10.1). Find out; do not assume.

## Acceptance criteria

- [x] The Notes say what decides between 28 and 55, from the pinned build's behaviour and source, and whether `surl` behaves as RFC 9000 section 10.1 says in both.
- [x] The test proves the same behaviour of `surl` (the idle connection is discarded and no partial upload stays) and is deterministic, or accepts exactly the two measured outcomes, each with the evidence it must show.
- [x] The test still fails when `surl` keeps the partial upload, shown once.
- [x] The class passes 20 times in a row on this computer.

## Notes

- **What decides 28 or 55** (static 8.21.0, Windows, `--trace-config all`; 25 runs with a 5 s pause: 19 x 28, 6 x 55). curl announces no `max_idle_timeout`, so ngtcp2 (`ngtcp2_conn_get_idle_expiry`, v1.23.0) uses surl's 2000 ms, raised to at least 3 PTO. 55: curl had read surl's ACK of its request before `read(stdin)` blocked; the timeout stays 2 s and `ngtcp2_conn_handle_expiry` gives `ERR_IDLE_CLOSE` 2 s after it resumes. 28: the ACK waited unread in the socket (seen as a packet read just after the resume, in all 19), so the RTT sample is the whole pause, 3 PTO outlasts `--max-time 10` (curl keeps sending keep-alive PINGs and never idle-closes). The sample inflation is inferred from ngtcp2's `compute_pto` and `ngtcp2_conn_update_rtt` (only `ack_delay` up to `max_ack_delay` is subtracted); curl does not print its RTT.
- **curl can block with its request unsent** (seen twice in about 30 class runs): ngtcp2 paces what follows the handshake, so surl never saw the upload. The old test passed there without proving anything; the test now feeds curl a byte at a time until surl's `.surl-upload-` file exists, then waits for surl to end the exchange (no fixed delay).
- **surl and RFC 9000 section 10.1**: in both outcomes it restarts its timer on a processed packet and on the first ack-eliciting packet sent since, advertises `max_idle_timeout` = `--idle-timeout`, and discards silently. It lacks the MUST floor of 3 PTO (BL-3058); on loopback the floor is far under 2 s, so it affects neither outcome and no production change was made here. BL-3057: the HTTP/3 log claims a `GOAWAY` that an already discarded connection never sent.
- **Shown to fail**: with `ContentUploadSession`'s temporary-file deletes removed, `AssertNothingUploaded` failed (3 entries, not 2); with `--idle-timeout 60`, the wait for "Exchange 1 ended" failed after 30 s. Both reverted.
- 30 consecutive runs of the class (12 tests each) passed, run one after another.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. The silent HTTP/3 upload test waits for surl to discard the connection and accepts curl's two measured exits, 28 and 55; 30 runs of the class passed
