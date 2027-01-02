---
id: BL-3276
title: Make surl-mcp go off line politely behind a tiny front door and stop after three failures
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3273]
touches: [Application/Surl.Mcp, Application/Surl.Mcp.UnitTests]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3276 — Make surl-mcp go off line politely behind a tiny front door and stop after three failures

## Goal

When `surl-mcp` cannot start or run, its host is told politely why, and after three failures it stays off until it, the host or a reset changes that.

## Context

Standard: `Standards/Compatibility.md` of https://github.com/StewartScottRogers/ohreallymedia (Stewart approved, 2027-01-01). BL-3266 checked each tool against it; its Notes hold the evidence.

Rules 1, 2, 3 and 5. The host starts `surl-mcp` directly; a crash or a start failure shows only as a lost server. The session already turns a tool failure into an error answer (`McpToolMethods`) and negotiates the MCP protocol revision (`McpProtocolVersions`). Decide the front door's shape in an ADR.

## Acceptance criteria

- [x] A start failure or crash of the real tool answers the MCP handshake with a message naming `surl-mcp`, the reason, and how to update or turn it off.
- [x] After three failures the front door does not start the real tool and says how to reset it.
- [x] A client asking for an unknown newer protocol revision still works, with a note.
- [x] Tests show each of these with injected faults.

## Notes

- Shape (ADR-0258): the same executable is the front door and, as a marked child process, the real tool.
- `FrontDoorTests` injects the faults (cannot start, crash, garbage, hang). `RealToolProcessTests` (Integration)
  runs the built `surl-mcp` behind the front door. A native AOT `win-x64` publish was tried by hand with a
  temporary `LOCALAPPDATA`.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. surl-mcp answers its client through a front door when it cannot start or ends badly, and stops starting after three failures (ADR-0258)
