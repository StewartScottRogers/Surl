---
id: BL-3200
title: Rewrite the help once SFTP makes peer links
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-3115, BL-3117]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Ssh.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.LooseningOptions.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.LooseningOptions.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/README.md, Application/Surl.Cli.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3200 — Rewrite the help once SFTP makes peer links

## Goal

The help, AI help, manual and `Surl.Api` say what `--allow-peer-links` does once SFTP makes links.

## Context

Part of BL-3090; ADR-0242. BL-3117 wired the option while the SSH server still answers `SYMLINK` with `OP_UNSUPPORTED`,
so these texts say no protocol server makes a link yet and that curl's `ln` and `symlink` exit 21. BL-3115 makes that
false. Also update `Surl.Composition.UnitLibrary/CLAUDE.md` if it says the same.

## Acceptance criteria

- [x] No text in `touches` says that no protocol server makes a peer link, or that curl exits 21 with the option on.
- [x] The `ssh` topic says what `ln` and `symlink` do with and without `--allow-peer-links` and `--allow-uploads`, as the code does.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

BL-3115 had already updated the security and ssh topics and the manual. This task changed the ssh topic (the answer with uploads off), `Surl.Api`'s README and `SurlServerOptions.AllowPeerLinks`. `Surl.Composition.UnitLibrary/CLAUDE.md` made no such claim.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. Help, AI help and Surl.Api say what --allow-peer-links does now SFTP makes links.
