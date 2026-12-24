---
id: BL-2976
title: Report what a computer lacks for working on Surl, and how to set it up
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2974]
touches: [Test-ComputerSetup.ps1, Documentation/Wiki/New-Computer.md, Documentation/Wiki/Home.md, README.md, Surl.slnx]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2976 — Report what a computer lacks for working on Surl, and how to set it up

## Goal

One read-only script says what a computer lacks for building, testing, publishing, recording upstream curl, and working the board, with the step that supplies each.

## Context

`hrdrClaudeNative.cmd` already installs git, Node.js, Claude Code and the .NET SDK and clones the repository; do not change it, and say on the page what it does and that its herdr step is not needed (`CLAUDE.md`, "Dark factory"). Not covered by it: the pinned builds in `UpstreamCurlBuilds.json`, checked by path and SHA-256; the Visual Studio installer folder native AOT needs; `gh` and its sign-in; the git name and email; whether `GIT_DIR` is wrongly set. Separate what is required to build and test from what is optional. Download nothing and change nothing: a new pinned build still needs Stewart's approval (ADR-0003). The page also says which Claude settings are in the repository, and that personal plugins and skills are not needed.

## Acceptance criteria

- [x] The script exits 0 when everything required is there and 1 when not, and each missing line names its remedy.
- [x] It works in Windows PowerShell 5.1, which a new computer has, and from a path with a space.
- [x] `Documentation/Wiki/New-Computer.md` goes from a bare Windows computer to green fast tests, and the wiki home and README link to it.

## Notes

- `-All` makes every group count towards the exit code; by default only what building and testing requires does.
- Checked on Windows x64 in Windows PowerShell 5.1 and PowerShell 7, from a copy in a folder with spaces, and with a child process given an empty PATH and ProgramFiles(x86), an SDK version nobody has, a wrong and an absent pinned file, a wrong GIT_DIR, no git identity and no gh sign-in.
- Not tried: Linux, macOS, Arm64, and the page on a bare computer (BL-2977, BL-2978 and later prove that).
- Every pinned build has a recorded source; curl.se may offer only its current release, so the 8.22.0 supplementary zip may no longer be downloadable.

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. Test-ComputerSetup.ps1 reports what a computer lacks, and New-Computer.md says how to set one up
