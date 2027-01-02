---
id: BL-3273
title: Make surl-mcp honour the tools-off switch and time limit every tool call
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Mcp, Application/Surl.Mcp.UnitTests, Application/Surl.Mcp.UnitLibrary, Protocols/Http/Surl.McpServing.UnitLibrary, Protocols/Http/Surl.McpServing.UnitTests]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3273 — Make surl-mcp honour the tools-off switch and time limit every tool call

## Goal

`surl-mcp` starts no work while the tools-off file exists and says so, and every tool call has a time limit.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rule 3 (and rule 5: a helper says it is quiet). The file is `%LOCALAPPDATA%\darkfactory\tools-off`, without `LOCALAPPDATA` `~/.local/share/darkfactory/tools-off`. Today only `wait_for_event` limits itself (60 s); `McpToolMethods.AnswerCallAsync` awaits a handler with no limit. Record the decision in an ADR. Tests set a temporary directory through the host's environment seam and never touch the real file.

## Acceptance criteria

- [x] With the file present, a tool call returns an `isError` result that names the file and says how to turn the tools back on, and no server starts.
- [x] A tool handler that never completes is answered with an `isError` result after the limit, shown by a test using a fake `TimeProvider`.
- [x] The build is clean and the fast tests pass on the touched projects with 100% line and branch coverage.

## Notes

- Decided in ADR-0257. `ToolsOffSwitch` (`Surl.Mcp.UnitLibrary`) refuses every `tools/call` while the file exists, `stop_server` and the read tools included; running servers stay up until the session ends.
- Every tool call is limited to 120 s by `McpSessionOptions.ToolCallTimeLimit`; the extended MCP server sets no limit and no refusal.
- Tests point `LOCALAPPDATA` at a temporary folder through the environment seam; the real switch was never touched.
- Fast suite: 109 of 109 test projects, 43169 passed, 13 skipped. Coverage 100% line and branch on `Surl.Mcp`, `Surl.Mcp.UnitLibrary` and `Surl.McpServing.UnitLibrary`.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. surl-mcp runs no tool while the tools-off file exists and says so, and answers every tool call within 120 s (ADR-0257)
