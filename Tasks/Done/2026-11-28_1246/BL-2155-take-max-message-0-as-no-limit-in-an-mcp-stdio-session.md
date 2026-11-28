---
id: BL-2155
title: Take --max-message 0 as no limit in an mcp+stdio: session
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2154]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: NFR-015
created: 2026-11-28
completed: 2026-11-28
---
# BL-2155 — Take --max-message 0 as no limit in an mcp+stdio: session

## Goal

`surl --max-message 0 mcp+stdio:` serves its session, reading messages and files with no message limit, instead of failing to build the session. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2157 re-states NFR-014 to NFR-016.

## Context

Found while working BL-2120 (2026-11-28). `Application/Surl.Composition.UnitLibrary/McpStdioComposition.cs` (`ServeAsync`) passes `(int)Math.Min(commandLine.Limits.MaxMessageBytes, int.MaxValue)` to `McpStdioSession.RunAsync`. With 0, `McpSessionOptions` throws `ArgumentOutOfRangeException` (it needs at least 1), and `McpReadFileTool` would refuse every answer. Pass `int.MaxValue` for 0, as `McpHttpRequestAnswerer` does for the HTTP transport. BL-2154 makes the line reader work at that value. ADR-0111's limits table bounds a stdio line and a `read_file` answer by `--max-message`. Stand-in: a test that runs `mcp+stdio:` with the limit off can read a large seeded file; the session is outside the event stream and the fault rules (ADR-0111), so nothing new is published.

## Acceptance criteria

- [x] A test in `McpStdioCompositionTests` with `--max-message 0` runs `initialize` to completion over in-memory streams.
- [x] A test in `McpStdioCompositionTests` with `--max-message 0` accepts a request line longer than 1048576 bytes and answers it.
- [x] A test with a small non-zero `--max-message` still answers `MessageTooLong` for a longer line.
- [x] `dotnet build Application/Surl.Composition.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Fix: `McpStdioComposition.ServeAsync` passes `int.MaxValue` for `--max-message` 0 or more than `int.MaxValue`, as `McpHttpRequestAnswerer` does over HTTP. The session and tools are unchanged.
- Tests: `ServeAsync_MaxMessageZeroInitialize_AnswersItWithItsResult` and `ServeAsync_MaxMessageZeroLineLongerThanTheDefaultLimit_AnswersIt` (both failed before the fix with `ArgumentOutOfRangeException`), `ServeAsync_MaxMessageOverIntMaxValue_AnswersTheRequest`, `ServeAsync_LineLongerThanMaxMessage_AnswersMessageTooLong`.
- No test calls `read_file` with the limit off: a `tools/call` still running when the input ends gets no response, so such a test would need its own gated stream. `read_file` is given the same number as the line limit, which the long-line test shows is above the default.
- No design decision (0 meaning no limit is already what the HTTP transport does), so no ADR; no exit code, public surface or `--aihelp` change.
- Feature stages run in the session without subagents, the change being one expression. Conformance skipped: upstream curl cannot speak `mcp+stdio:`.
- A line longer than `Array.MaxLength` with the limit off is already filed as BL-2162.
- Verify: solution build with `-warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests 30969 passed, 0 failed, 3 skipped (`Surl.Composition.UnitTests` 978 of 978).

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. surl --max-message 0 mcp+stdio: serves its session with no message limit
