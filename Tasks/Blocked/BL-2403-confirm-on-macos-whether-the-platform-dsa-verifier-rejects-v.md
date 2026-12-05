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
completed:
---
# BL-2403 — Confirm on macOS whether the platform DSA verifier rejects valid ssh-dss signatures

## Goal

It is known, from a run on a macOS CI runner, whether .NET's platform `DSA.VerifyData` there rejects `ssh-dss` signatures that Surl's hand-built signer makes and a FIPS 186-4 verifier accepts. If it does, the signatures it rejects are captured as fixed test vectors.

## Context

BL-2402 (2026-12-05) traced a one-off macOS failure of `SshHostKeyFileTests.Read_DsaKeyWithWeakAlgorithms_SignsSshDssThatTheKeyVerifies` (run 47521962651) by elimination. A hand-written verifier, `SshDsaHostKeyTests.VerifiesByHand`, accepts every signature from `SshDsaHostKey.SignHash` for fixed nonces k = 1 to 3000. So the platform verifier on macOS is the suspect, but nothing has observed it rejecting a valid signature. BL-2402's tests now verify by hand, so they no longer exercise the platform verifier.

To settle it, a test marked `[OSCondition(OperatingSystems.OSX)]` signs with fixed nonces over a wide range (k = 1 to 100000, or more, while the job stays under a minute). For each signature it checks both the hand verifier and `DSA.VerifyData(..., DSASignatureFormat.IeeeP1363FixedFieldConcatenation)`, and reports every k where they disagree. Dispatch CI once (`dispatch-workflow.ps1 -Workflow ci.yml`) and read the macOS job's output.

What it means for Surl: Surl never verifies DSA with the platform. Upstream curl (libssh2) verifies Surl's host-key signatures on the client side, and that is the oracle. So a platform defect affects only tests, while a signer defect would affect real clients.

## Acceptance criteria

- [ ] Notes record the run id and every nonce where the platform verifier and the hand verifier disagree, or that none did over the stated range.
- [ ] If any disagree, a test pins one such signature as a fixed vector that the hand verifier accepts, and Notes say which component is wrong, with the evidence.
- [ ] If the signer turns out to be at fault, a follow-up task is filed for the signer fix.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Blocked. Waiting for run:47528795340 (ci.yml)
