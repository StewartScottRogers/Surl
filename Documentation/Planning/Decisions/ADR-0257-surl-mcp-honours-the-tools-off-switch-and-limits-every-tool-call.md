# ADR-0257 — surl-mcp honours the tools-off switch and limits every tool call

- **Status:** Accepted
- **Date:** 2027-01-01
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3273.
- **Amends:** [ADR-0103](ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md)
  decisions 1 and 2.

## Context

The compatibility standard Stewart approved on 2027-01-01 (`Standards/Compatibility.md` of ohreallymedia) applies
to MCP servers. Rule 3: every call has a time limit, and one file outside the host turns off all our tools:
`%LOCALAPPDATA%\darkfactory\tools-off` (without `LOCALAPPDATA`, `~/.local/share/darkfactory/tools-off`). Rule 5: a
helper goes quiet and says so. `surl-mcp` limited only `wait_for_event` (60 s) and did not look for the file.

## Decision

1. While the file exists, `surl-mcp` runs no tool: every `tools/call` is answered with an `isError` result that
   names the file and says to delete it to turn the tools back on. That includes the tools that only read and
   `stop_server`, so that "off" means one thing. The file is looked for on each call, so no restart is needed.
   `initialize`, `ping`, `tools/list` and the `surl://aihelp` resources still answer: the host stays as it was.
2. A server already running when the file appears keeps running until the session ends, which stops it.
   `surl-mcp` starts no watcher.
3. Only a file counts, not a folder of that name, as in Surl's hooks. `LOCALAPPDATA` that is set but empty counts
   as unset.
4. Every tool call waits at most 120 seconds for its tool, on the host's `TimeProvider`: twice the longest wait
   `wait_for_event` accepts. Past it the tool's cancellation token is cancelled, the call is answered with an
   `isError` result saying it may still finish, and one line goes to standard error.
5. The limit and the refusal are optional settings of `McpSessionOptions` in the shared MCP core, off unless
   set. The extended MCP server (`Surl.Extended.Protocol.McpServer`) sets neither and behaves as before.
6. A malformed call (unknown tool, bad arguments) is still answered `-32602`, whether the file exists or not.

## Consequences

- A tool that ignores its token can finish after its call was answered; a `start_server` that does so leaves a
  server that `list_servers` shows.
- The limit is on waiting for the tool's task. A handler that blocked its thread before its first `await` would not
  be cut off; handlers are written async (root `CLAUDE.md`).
