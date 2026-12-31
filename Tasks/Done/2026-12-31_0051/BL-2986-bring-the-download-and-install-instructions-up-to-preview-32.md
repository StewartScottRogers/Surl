---
id: BL-2986
title: Bring the download and install instructions up to preview.32
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [DOWNLOAD.md, README.md, Documentation/Product/Product-Overview.md, Documentation/Wiki/Running-The-Repository.md, Application/Surl.Console/README.md, Application/Surl.Mcp/README.md, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2986 — Bring the download and install instructions up to preview.32

## Goal

Someone who follows the download or install instructions gets 0.4.0-preview.32, and is told what it does not hold.

## Context

`DOWNLOAD.md` calls v0.1.12 the latest release and says no release has pushed `Surly.Surl.Console`; every release since 0.1.13 has. Measured on 2026-12-24: `dotnet tool install Surly.Surl.Console` installs 0.1.18, the newest version that is not a preview, and with `--prerelease` it installs 0.4.0-preview.32. `dotnet add package` and `dotnet dnx` have the same option. preview.32 has no osx-arm64 files, so `install.sh` finds none on an Apple silicon Mac; the newest release that has them is v0.4.0-preview.30. The same instructions are in `README.md`, `Documentation/Product/Product-Overview.md` and the package READMEs.

## Acceptance criteria

- [x] `DOWNLOAD.md` and `README.md` name v0.4.0-preview.32, and no page says that `Surly.Surl.Console` is still to be pushed.
- [x] Every command that installs or runs a Surl package from nuget.org has `--prerelease`, and each form has been run.
- [x] `DOWNLOAD.md` says that preview.32 has no Apple silicon files, and gives a command that works there.
- [x] The release steps in `Running-The-Repository.md` include updating `DOWNLOAD.md` and `README.md`.

## Notes

`surl --aihelp` gave the same commands and was corrected too; `AiHelpTextTests` now lists `--prerelease` as dotnet's option. The Apple silicon command was run on Windows with `uname` faked: it installed the preview.30 Mach-O binary, which was not run on a Mac; preview.32 answered 404. Fast suite: 106 projects, 40,473 passed, 0 failed, 12 skipped.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. the download and install instructions name preview.32 and every nuget.org command takes previews
