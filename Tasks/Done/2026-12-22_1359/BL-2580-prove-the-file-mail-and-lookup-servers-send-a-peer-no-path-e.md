---
id: BL-2580
title: Prove the file, mail and lookup servers send a peer no path, error text, user name or version (NFR-019: ftp, smtp, imap, pop3, dict, gopher, tftp, smb, ssh)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2576, BL-2578]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/PeerDisclosureTests.cs, Protocols/Mail/Surl.Protocol.Smtp.UnitTests/PeerDisclosureTests.cs, Protocols/Mail/Surl.Protocol.Imap.UnitTests/PeerDisclosureTests.cs, Protocols/Mail/Surl.Protocol.Pop3.UnitTests/PeerDisclosureTests.cs, Protocols/Lookup/Surl.Protocol.Dict.UnitTests/PeerDisclosureTests.cs, Protocols/Lookup/Surl.Protocol.Gopher.UnitTests/PeerDisclosureTests.cs, Protocols/FileTransfer/Surl.Protocol.Tftp.UnitTests/PeerDisclosureTests.cs, Protocols/FileTransfer/Surl.Protocol.Smb.UnitTests/PeerDisclosureTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/PeerDisclosureTests.cs]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-11
---
# BL-2580 — Prove the file, mail and lookup servers send a peer no path, error text, user name or version (NFR-019: ftp, smtp, imap, pop3, dict, gopher, tftp, smb, ssh)

## Goal

The file-transfer, mail and lookup servers' tests prove no byte sent to a peer holds a planted path, error text, user name or version.

## Context

Layer 2 of ADR-0207: for each scheme named in the title, a test class `PeerDisclosureTests` in the server's own `.UnitTests` project plants `PlantedPeerSecrets` values (a path, a user name, an exception message, a version string) behind the server's failure paths, drives them with the server's existing test doubles, and asserts the bytes sent to the peer contain none of them. ADR-0207 (`Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md`), NFR-019 in `Documentation/Product/Requirements.md`, ADR-0006 section 3 and Amendment 9. The planted values and the opt-in link are BL-2578's; the scheme's row is in `Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs`, which BL-2578 seeds with this task's ID in `KnownGaps`.

## Acceptance criteria

- [x] Each of ftp, ftps, smtp, smtps, imap, imaps, pop3, pop3s, dict, gopher, gophers, tftp, smb, smbs, scp and sftp (SSH's banner stays `SSH-2.0-surl`) has a `PeerDisclosureTests` class in its `.UnitTests` project that uses `PlantedPeerSecrets`.
- [x] Each class drives at least a failed login or refused command, a missing or unreadable object, an internal fault (an injected store or filesystem exception carrying the planted path, user name and message), and a limit refusal, and asserts every byte the peer receives is free of the planted values.
- [x] A server whose answer did contain a planted value is fixed in its own library, with the fix covered; a fix too big for this task is filed as a task, not absorbed.
- [x] The schemes' rows leave `KnownGaps` in `PeerDisclosureCoverageTests` and move to `Checked` naming these classes; the coverage tests pass.
- [x] Version numbers in a peer-bound byte are only those Amendment 9 decision 2 names, each from its constant; no other.
- [x] `dotnet build -warnaserror` is clean, and the fast tests of the touched projects pass with 100% line and branch coverage kept.

## Notes

- 2026-12-10: A `PeerDisclosureTests` class now sits in each of the Ftp, Smtp, Imap, Pop3, Dict, Gopher, Tftp, Smb and Ssh `.UnitTests` projects (`UsesPlantedPeerSecrets` set in each csproj). Each drives a refused login or command, a missing object, injected IO, access-denied and (where the server lets it escape) other store exceptions carrying every planted value, and a limit refusal, and asserts every peer-bound byte (control and data connections for FTP, datagrams for TFTP, decrypted payloads and channel bytes for SSH) is free of them. No server leaked a planted value, so no production change and no follow-up task. Gopher and SMB have no connection-refusal writer (ADR-0006 section 5 answers a refused Gopher connection with a bare close), so they have no refusal test. Exceptions the servers do not catch (InvalidOperationException from a failing store) escape to the serving engine, which closes the connection; the tests assert the bytes sent before it. `Checked` rows name `PeerDisclosureTests` (the coverage test finds the first class of that name, so its check of the planted-values mention is only as strong as that first match).
## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ftp, smtp, imap, pop3, dict, gopher, tftp, smb, scp and sftp each have a PeerDisclosureTests class proving no planted value reaches a peer; the schemes are Checked
