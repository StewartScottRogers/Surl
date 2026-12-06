---
id: BL-2409
title: Align Surl.Cli.UnitLibrary CLAUDE.md mailbox reader names and the SMTP AI help size limit with the code
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2409 — Align Surl.Cli.UnitLibrary CLAUDE.md mailbox reader names and the SMTP AI help size limit with the code

## Goal

Surl.Cli.UnitLibrary's CLAUDE.md names only members that exist, and the SMTP AI help
size-limit sentence is true with `--mail-delivered-to`.

## Context

Found by the 2026-12-05 align-and-document audit. Docs only; no behaviour change.

1. `Application/Surl.Cli.UnitLibrary/CLAUDE.md:120-122`: "`ConfiguredMailboxReader.ReadWithSettings`
   (`ShapeWithSettings`) also reads `quota=<bytes>` ... `ConfiguredMailboxReader.Read` (`Shape`)
   is the one `--mailbox` reader". Neither `ReadWithSettings` nor `ShapeWithSettings` exists
   in the repository; `ConfiguredMailboxReader.cs:15,28,118` has only `Shape`, `Reading` and
   `Read`, and `Read` is the reader that handles `quota` and `folders` (`QuotaKey`,
   `FoldersKey`, lines 37-40). Reword so one reader is named.
2. `Application/Surl.Cli.UnitLibrary/AiHelpProse.cs:421-426` (smtp topic, last paragraph, the
   `--max-filesize` sentence): "counted with the `Return-Path` and `Received` fields surl
   adds". With `--mail-delivered-to` the longest owner's `Delivered-To` lines count too
   (`Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/SmtpSession.cs:344-345`; glossary row
   "trace fields"). Add the clause. Check the AiHelpExamples smtp entry does not pin the old
   wording.

## Acceptance criteria

- [x] CLAUDE.md names no `ReadWithSettings` or `ShapeWithSettings`; `grep -rn "WithSettings" Application/Surl.Cli.UnitLibrary` finds nothing.
- [x] The smtp AI help paragraph says Delivered-To lines count against `--max-filesize` when `--mail-delivered-to` is given.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green (AiHelpProse is pinned by tests).

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Cli CLAUDE.md names only the one --mailbox reader and the smtp AI help counts Delivered-To lines against --max-filesize
