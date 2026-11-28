---
id: BL-2154
title: Keep the MCP input line reader reading messages at a message limit of int.MaxValue
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.McpServing.UnitLibrary, Protocols/Http/Surl.McpServing.UnitTests]
requirement: NFR-015
created: 2026-11-28
completed: 2026-11-28
---
# BL-2154 — Keep the MCP input line reader reading messages at a message limit of int.MaxValue

## Goal

An MCP stdio session whose message limit is `int.MaxValue` reads its messages instead of discarding every one. This task changes nothing in `Documentation/Product/Requirements.md`; BL-2157 re-states NFR-014 to NFR-016.

## Context

Found while planning the `--max-message 0` fixes of BL-2120 (2026-11-28). In `Protocols/Http/Surl.McpServing.UnitLibrary/McpInputLineReader.cs`, `Append` discards a line when `_line.WrittenCount + bytes.Length > _maximumMessageBytes + 1`. At `int.MaxValue` the sum overflows `int` (the build checks no overflow), so every line is discarded as too long. Compare in `long`. `int.MaxValue` is what `surl` gives `mcp+stdio:` for `--max-message` 2147483647 or more, and what BL-2155 maps `--max-message 0` to. Check the library's other arithmetic on `MaximumMessageBytes` (`McpRequestDispatcher`) for the same fault. `McpSessionOptions` keeps its least value of 1. Stand-in: a host that turns the limit off through this library gets its messages answered; no store or event is involved.

## Acceptance criteria

- [x] A test in `McpInputLineReaderTests` reads a message with a maximum of `int.MaxValue`.
- [x] A test in `McpStreamSessionTests` with `McpSessionOptions` of `int.MaxValue` answers a request with its result, not `MessageTooLong`.
- [x] The existing tests for a small maximum still discard a longer line.
- [x] `dotnet build Protocols/Http/Surl.McpServing.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Fix: `McpInputLineReader.Append` compares `(long)_line.WrittenCount + bytes.Length > _maximumMessageBytes + 1L`. The library's other uses of the limit (`EndLine`, `McpRequestDispatcher.AnswerAsync`) compare without adding, so they cannot overflow.
- Tests: `ReadAsync_MaximumOfIntMaxValue_ReturnsEachWholeLine` and `RunAsync_MaximumMessageBytesOfIntMaxValue_AnswersTheRequestWithItsResult`; both failed before the fix.
- No exit code, public surface or `--aihelp` change, and no design decision, so no ADR. Conformance stage skipped: upstream curl cannot speak `mcp+stdio:`, so there is nothing to measure.
- Dropped two stale "(planned)" markers in the library's `CLAUDE.md` (both projects exist).
- Set aside, filed as BL-2162: a line longer than `Array.MaxLength` under such a limit is expected (not measured) to throw `OutOfMemoryException`.
- Verify: solution build with `-warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests all passed (`Surl.McpServing.UnitTests` 290 of 290).

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. An MCP stdio session with a message limit of int.MaxValue reads and answers its messages
