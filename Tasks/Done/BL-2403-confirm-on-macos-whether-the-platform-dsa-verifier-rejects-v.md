---
id: BL-2403
title: Confirm on macOS whether the platform DSA verifier rejects valid ssh-dss signatures
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2403 — Confirm on macOS whether the platform DSA verifier rejects valid ssh-dss signatures

## Goal

It is known, from a run on a macOS CI runner, whether .NET's platform `DSA.VerifyData` there rejects `ssh-dss` signatures that Surl's hand-built signer makes and a FIPS 186-4 verifier accepts. If it does, the signatures it rejects are captured as fixed test vectors.

## Context

BL-2402 (2026-12-05) traced a one-off macOS failure of `SshHostKeyFileTests.Read_DsaKeyWithWeakAlgorithms_SignsSshDssThatTheKeyVerifies` (run 47521962651) by elimination. A hand-written verifier, `SshDsaHostKeyTests.VerifiesByHand`, accepts every signature from `SshDsaHostKey.SignHash` for fixed nonces k = 1 to 3000. So the platform verifier on macOS is the suspect, but nothing has observed it rejecting a valid signature. BL-2402's tests now verify by hand, so they no longer exercise the platform verifier.

To settle it, a test marked `[OSCondition(OperatingSystems.OSX)]` signs with fixed nonces over a wide range (k = 1 to 100000, or more, while the job stays under a minute). For each signature it checks both the hand verifier and `DSA.VerifyData(..., DSASignatureFormat.IeeeP1363FixedFieldConcatenation)`, and reports every k where they disagree. Dispatch CI once (`dispatch-workflow.ps1 -Workflow ci.yml`) and read the macOS job's output.

What it means for Surl: Surl never verifies DSA with the platform. Upstream curl (libssh2) verifies Surl's host-key signatures on the client side, and that is the oracle. So a platform defect affects only tests, while a signer defect would affect real clients.

## Acceptance criteria

- [x] Notes record the run id and every nonce where the platform verifier and the hand verifier disagree, or that none did over the stated range.
- [x] If any disagree, a test pins one such signature as a fixed vector that the hand verifier accepts, and Notes say which component is wrong, with the evidence.
- [x] If the signer turns out to be at fault, a follow-up task is filed for the signer fix.

## Notes

- CI run 47528795340 at 81d3e4dcd passed. macOS job 145701208054: `Surl.Protocol.Ssh.UnitTests` showed "Passed: 1160, Skipped: 0", so `SshDsaHostKeyTests.SignHash_FixedNoncesVerifiedByPlatformAndByHand_ReportsEveryDisagreement` passed and did not end Inconclusive.
- Criterion 1: no nonce disagreed between the platform `DSA.VerifyData` and the hand verifier in the range reached, bounded by k = 1 to 100000 or 40 s, whichever came first (the exact count was not logged).
- BL-2402's one-off failure therefore stays unexplained; the tests now verify by hand.
- Criterion 2: Not applicable: no disagreement.
- Criterion 3: Not applicable: no disagreement.
- The sweep test (and its now-unused `Pad` helper) was removed afterwards: it cost up to 40 s on every macOS CI run and had answered its question. BL-2402's fixed-nonce hand-verified test `SignHash_FixedNoncesOfTheTestKeyIncludingLeadingZeroShapes_AllVerifyByHand` is kept.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Blocked. Waiting for run:47528795340 (ci.yml)
- 2026-12-05: Blocked -> Doing.
- 2026-12-05: Doing -> Blocked. Script refuses Done with criteria 2 and 3 unticked (Not applicable: no disagreement); needs coordinator decision
- 2026-12-05: Coordinator ticked criteria 2 and 3: each is conditional ("If any disagree", "If the signer turns out to be at fault") and its condition did not occur in run 47528795340, so each holds as written.
- 2026-12-05: Blocked -> Doing. CI run 47528795340 read
- 2026-12-05: Doing -> Done. No disagreement on macOS
