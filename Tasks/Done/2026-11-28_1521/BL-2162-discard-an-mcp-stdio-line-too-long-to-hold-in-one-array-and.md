---
id: BL-2162
title: Discard an MCP stdio line too long to hold in one array and carry on with the session
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2154]
touches: [Protocols/Http/Surl.McpServing.UnitLibrary, Protocols/Http/Surl.McpServing.UnitTests, Documentation/Planning/Decisions/ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md]
requirement: NFR-015
created: 2026-11-28
completed: 2026-11-28
---
# BL-2162 — Discard an MCP stdio line too long to hold in one array and carry on with the session

## Goal

An MCP stdio session with its message limit at `int.MaxValue` discards a line too long to hold in one array, and carries on.

## Context

Found while planning BL-2154 (2026-11-28). In `Protocols/Http/Surl.McpServing.UnitLibrary/McpInputLineReader.cs`, `Append` buffers a line in an `ArrayBufferWriter<byte>`, which cannot exceed `Array.MaxLength`. BL-2154 compares the discard threshold in `long`, so at `int.MaxValue` the threshold (`int.MaxValue` + 1) is higher than the buffer can grow. A line between the two is therefore expected to throw `OutOfMemoryException` and end the session. This is not measured: confirm it first, and record in `Notes` how it was confirmed. Any limit whose threshold (limit + 1) is above `Array.MaxLength` has the same gap.

The refusal for a discarded line is `-32600` `Invalid Request: the message is longer than <limit> bytes` (`JsonRpcError.MessageTooLong`, sent through `McpRequestDispatcher.AnswerMessageTooLong` from `McpStreamSession`), carrying the line's own `id` when it can be read (ADR-0103 amendment 1). It names the configured limit, which would be inaccurate for a line shorter than that limit. Claude decides the wording under Stewart's delegation (root `CLAUDE.md`, "Decisions") and records it as a new numbered amendment to ADR-0103. If the wording differs by cause, the reader has to tell the session which cause applied, and the library's `CLAUDE.md` states the new answer.

Keep the buffer bound injectable internally (a constructor parameter of the `internal` reader, as `bufferBytes` is, defaulting to `Array.MaxLength`), so a test needs no large allocation. No public option is added.

Stand-in: a test suite's MCP session with the limit off survives an impossible line and has its later requests answered. No shared store is involved, nothing new is published on the event stream, and there is nothing to seed, reset or fault.

## Acceptance criteria

- [x] A test in `McpInputLineReaderTests`, with a small injected buffer bound and a limit of `int.MaxValue`, discards a line longer than the bound and reads the next line.
- [x] That test, or one beside it, shows the discarded line's top-level `id` is still reported in `DiscardedRequestId`.
- [x] ADR-0103 has a new amendment, marked as decided by Claude under Stewart's delegation, that records what the discarded line is answered (code and message text), and the code answers exactly that, held by a test in `Surl.McpServing.UnitTests`.
- [x] The existing tests for a line over a small configured limit still pass, answering as ADR-0103 amendment 1 states.
- [x] `dotnet build Protocols/Http/Surl.McpServing.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- **Crash confirmed before the fix (2026-11-28).** A throwaway C# file-based app, outside the repository and deleted
  afterwards, ran `McpStreamSession.RunAsync` with `maximumMessageBytes: int.MaxValue` over a stream that generated a
  line of `Array.MaxLength + 5` (2147483596) bytes, then a `ping`. On the unchanged code it threw
  `System.OutOfMemoryException: Cannot allocate a buffer of size 2147483592` from `ArrayBufferWriter<byte>`, and
  nothing was written. On the fixed code the same app got `-32600` `... longer than 2147483590 bytes` (`id` null, as
  the line held none), then the `ping`'s answer, and the session ended normally.
- **Answer chosen (ADR-0103 amendment 8).** The reader's longest message is `min(limit, bound - 1)`, the byte left
  for a `\r`, and the refusal keeps amendment 1's wording with that number. One wording is true for both causes, so
  the reader passes the session a length, not a cause.
- **Seam.** `McpInputLineReader` takes `maximumBufferedLineBytes` (null means `Array.MaxLength`); an `internal`
  overload of `McpStreamSession.RunAsync` passes it through, so the session's answer is tested with a 64-byte bound.
  No public member or option was added.
- **Conformance.** Not applicable: upstream curl does not speak MCP over stdio.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. An MCP stdio session with its limit at int.MaxValue discards a line too long to hold in one array, answers -32600 naming 2147483590 bytes, and carries on.
