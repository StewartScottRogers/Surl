---
id: BL-3063
title: Sign and verify DSA by hand everywhere, not with the platform DSA macOS gets wrong
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Cryptography/Surl.TlsSrp.UnitLibrary, Cryptography/Surl.TlsSrp.UnitTests]
requirement: NFR-002
created: 2026-12-27
completed: 2026-12-27
---
# BL-3063 — Sign and verify DSA by hand everywhere, not with the platform DSA macOS gets wrong

## Goal

No DSA signature Surl makes or checks, and none its tests make or check, depends on the platform's DSA, which on macOS now and then fails.

## Context

- Release run 52184562434 (`v0.4.0-preview.37`), job `Fast tests osx-x64 (protocols)`, first attempt: `SshUserKeySignatureTests.Verifies_SshDssSignatureOfTheData_IsTrue` threw "ASN1 corrupted data" inside the platform's `DSA.SignData`, called by the test to make a client's signature. The same files had passed in trial release run 52174401393.
- BL-1388 made `SshDsaHostKey` sign by hand for this reason, and BL-2402 made two tests verify by hand.
- Two places in the product still use the platform: `SshUserKeySignature.VerifiesDsa` (a client's `ssh-dss` login, only with `--allow-weak-ssh-algorithms`) and `TlsSrpServerCertificate.Sign` with a DSA certificate (TLS-SRP). On macOS the first may refuse a right signature and the second may throw. Neither has been observed.

## Acceptance criteria

- [x] `VerifiesDsa` checks by hand (FIPS 186-4, section 4.7), including the range of r and s, and refuses values that form no DSA key without throwing.
- [x] `TlsSrpServerCertificate` signs with a DSA key by hand, for every length of q it accepts today, and writes the DER `Dss-Sig-Value` right when r or s has a leading zero byte or its top bit set.
- [x] No test makes or checks a DSA signature with the platform's DSA, except where the platform is the independent check of the hand-made code, and then not on macOS.
- [x] Signing and verifying exist once, shared as ADR-0002 allows; an ADR (a new one or an amendment) records where and why.
- [x] Coverage of each library changed is 100% line and branch.

## Notes

- The code is `Surl.Cryptography.Dsa.UnitLibrary` (`FipsDsa`); ADR-0235 records where, why, and what a caller can see differ.
- Changed outside `touches`: the new library and its tests, `Surl.slnx`, ADR-0002, ADR-0235, the decisions index, `Product-Overview.md`, `ProtocolIsolationTests.cs`.
- Root `CLAUDE.md`'s layout list names `Surl.Cryptography.*` as a group, so it needs no change.
- Not verified on macOS from the lane; CI and the release run there.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. DSA is signed and verified by hand in Surl.Cryptography.Dsa (ADR-0235); no product or test signature relies on the platform's DSA on macOS
