---
id: BL-2728
title: Write --resumable-uploads' --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2726, BL-2721, BL-2813]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2728 — Write --resumable-uploads' --aihelp prose and examples

## Goal

`surl --aihelp http` explains resumable uploads:
- the opt-in and the two protocols;
- where an incomplete upload lives;
- the `409` and `412` rules;
- how a test breaks an append with `--fault "drop;after-received-bytes=<n>;command=PATCH"` (not `after-bytes`, which counts bytes sent).

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13. BL-2726 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl lines are upstream curl's, sending tus requests by hand (`-X POST -H "Tus-Resumable: 1.0.0" -H "Upload-Length: ..."`, then `-X PATCH --data-binary`), since 8.21.0 has no `--resumable-upload`. This task depends on BL-2721 only because both edit the http topic's files.

## Acceptance criteria

- [x] The prose names the opt-in, both protocols, the staging rule, the error answers and the fault.
- [x] One example creates, appends and completes a tus upload with upstream curl's requests.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Added one http About paragraph (opt-in, both protocols, staging, 409/412/460/415/404, lifetime and limits, the after-received-bytes fault, uploads store) and two http examples (tus create+append; fault then HEAD).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 decided: the fault spelling is after-received-bytes; the prose also names --resumable-upload-lifetime and the uploads store; depends on BL-2813.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --aihelp http explains resumable uploads; two examples (tus create+append, fault then HEAD)
