---
id: BL-2986
title: Bring the download and install instructions up to preview.32
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [DOWNLOAD.md, README.md, Documentation/Product/Product-Overview.md, Documentation/Wiki/Running-The-Repository.md, Application/Surl.Api/README.md, Application/Surl.Console/README.md, Application/Surl.Mcp/README.md]
requirement: none
created: 2026-12-24
completed:
---
# BL-2986 — Bring the download and install instructions up to preview.32

## Goal

Someone who follows the download or install instructions gets 0.4.0-preview.32, and is told what it does not hold.

## Context

`DOWNLOAD.md` calls v0.1.12 the latest release and says no release has pushed `Surly.Surl.Console`; every release since 0.1.13 has. Measured on 2026-12-24: `dotnet tool install Surly.Surl.Console` installs 0.1.18, the newest version that is not a preview, and with `--prerelease` it installs 0.4.0-preview.32. `dotnet add package` and `dotnet dnx` have the same option. preview.32 has no osx-arm64 files, so `install.sh` finds none on an Apple silicon Mac; the newest release that has them is v0.4.0-preview.30. The same instructions are in `README.md`, `Documentation/Product/Product-Overview.md` and the package READMEs.

## Acceptance criteria

- [ ] `DOWNLOAD.md` and `README.md` name v0.4.0-preview.32, and no page says that `Surly.Surl.Console` is still to be pushed.
- [ ] Every command that installs or runs a Surl package from nuget.org has `--prerelease`, and each form has been run.
- [ ] `DOWNLOAD.md` says that preview.32 has no Apple silicon files, and gives a command that works there.
- [ ] The release steps in `Running-The-Repository.md` include updating `DOWNLOAD.md` and `README.md`.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
