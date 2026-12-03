---
id: BL-2356
title: Serve scp -r so a recursive SCP upload writes a tree and refuses its read-only files
priority: Low
assignee: Claude
pipeline: protocol
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2356 — Serve scp -r so a recursive SCP upload writes a tree and refuses its read-only files

## Goal

An `scp -r -t` command writes the tree its `D`, `C` and `E` lines describe into the content store, refusing a read-only file in it while writing the others.

## Context

Found by BL-2324. `SshScpCommand` refuses `-r` (`-r is not served`) and `ScpControlLine` answers a `D` or `E`
line `received directory without -r` (ADR-0054). curl never sends `-r`; a test using surl as a stand-in with
another SCP client (`scp -O -r`) would. Start with an ADR amending ADR-0054 that says how `-r` is answered,
sink mode first; split source mode off if the task grows. Every refusal keeps the secure-by-default rules
(`--allow-uploads`, share access, hidden names, `--max-filesize`, read-only files per ADR-0198).

## Acceptance criteria

- [x] An ADR amending ADR-0054 states how surl answers `scp -r -t`: the `D`, `C` and `E` lines, directory creation, and each refusal.
- [x] A `ScpUploadHandlerTests` test of a recursive upload shows a read-only file inside the tree answered `\x01scp: <path>: Permission denied\n` while its siblings are written.
- [x] A test shows a recursive upload cannot write outside the served root or without `--allow-uploads`.
- [x] `dotnet build` is clean; the SSH library keeps 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. scp -r -t serves a recursive upload; build clean, Ssh library coverage and complexity measured clean
