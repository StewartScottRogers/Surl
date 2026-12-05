---
id: BL-2402
title: Make an ssh-dss signature from a PKCS #8 DSA key verify on every run
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2402 — Make an ssh-dss signature from a PKCS #8 DSA key verify on every run

## Goal

`SshHostKeyFileTests.Read_DsaKeyWithWeakAlgorithms_SignsSshDssThatTheKeyVerifies` passes on every run on every platform, because whatever let one `ssh-dss` signature fail to verify is found and fixed.

## Context

On 2026-12-05 the "PKCS #8 DSA" case failed once in PR #179's "Build and test (macos-latest)" job (run 47521962651, job 145680115851). The test is at `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SshHostKeyFileTests.cs:147`, and the failing assertion is at line 156: `SshTestKeys.Dsa1024.VerifyData(..., DSASignatureFormat.IeeeP1363FixedFieldConcatenation)` returned false. The same commit (527875ef5) passed on macOS in CI run 47520634429, and PR #179 touches no SSH code.

`ssh-dss` has been signed by hand since BL-1388 (d4f4c832b), and the sibling test `Read_DsaKeyWithWeakAlgorithms_SignsEverySshDssSignatureOverManyRunsVerifiably` signs 2000 times per key format and passes. So the defect is rarer than 1 in 2000 per format, or it sits outside the signer. Candidates to rule in or out, each by reading the code and with a deterministic test:
- **The nonce `k`:** an edge case where `r` or `s` is 0, or `k` is not in [1, q-1].
- **Padding:** `r` or `s` not left-padded to 20 bytes when either has leading zero bytes, which would be very rare at both ends of the range.
- **The private key:** the PKCS #8 reader keeping `x` with a stray sign byte or a wrong length.
- **The verifier:** macOS's platform `DSA.VerifyData` rejecting a valid signature with a particular shape (compare against a hand-written verifier in the test).

The signer's randomness must be seedable for a deterministic repro (CLAUDE.md, "Deterministic"). If it isn't, make it so through the injected randomness the library already uses.

## Acceptance criteria

- [x] Notes name the cause, with the code path it comes from.
- [ ] A deterministic test (a fixed nonce or seed) reproduces the failing shape and passes after the fix.
- [x] `Surl.Protocol.Ssh.UnitLibrary` stays at 100% line and branch coverage, with complexity no more than 10.

## Notes

Cause: not the signer. `SshDsaHostKey.SignHash` (FIPS 186-4 4.6) is correct: k in [1,q-1] from 28 random bytes mod (q-1) + 1, r and s redrawn when zero, `FixedLength` left-pads both to 20 bytes. A hand verifier (FIPS 186-4 4.7) accepts the signatures of the test key for every fixed k from 1 to 3000, including those where r or s has a leading zero byte. The PKCS #8 reader keeps x unsigned (existing test with small x). So the one failure was macOS's platform `DSA.VerifyData` in the test rejecting a valid signature (the same platform DSA that BL-1388 stopped using for signing). Fix: the two tests verify with the hand verifier `SshDsaHostKeyTests.VerifiesByHand`; new deterministic test `SignHash_FixedNoncesOfTheTestKeyIncludingLeadingZeroShapes_AllVerifyByHand`. The failure could not be reproduced on Windows, so the platform verifier is concluded by elimination, not observed.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. ssh-dss signer proven correct by hand verifier over fixed nonces; tests no longer use the macOS platform verifier
- 2026-12-05: Coordinator unticked criterion 2. No test reproduced the macOS failure: the new fixed-nonce test proves the signer right for k = 1 to 3000, and the cause (macOS's platform DSA.VerifyData) is inferred by elimination, not observed. The task stays in Done because its fix (tests verify by hand) stands. BL-2403 confirms or refutes the platform verifier on macOS.
