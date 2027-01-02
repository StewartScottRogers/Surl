# ADR-0258 — surl-mcp talks to its client through a front door that runs the real tool as a child process

- **Status:** Accepted
- **Date:** 2027-01-01
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3276.
- **Amends:** [ADR-0103](ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md)
  decision 2; [ADR-0257](ADR-0257-surl-mcp-honours-the-tools-off-switch-and-limits-every-tool-call.md) is unchanged.

## Context

The compatibility standard (`Standards/Compatibility.md` of ohreallymedia) asks in rule 1 for a very small piece
between the host and the real tool that answers politely on any failure; in rule 2 for a newer, untested host to
keep working with a note; in rule 3 for time limits, no restarting, and the tool turning itself off after three
failures. An MCP client started `surl-mcp` directly, so a start failure or crash showed only as a lost server.

## Decision

1. **Same executable, two roles.** The front door is a few files of `Surl.Mcp` (`FrontDoor*`), not a new project,
   so the package, `server.json` and release archives stay as they are. It runs when standard input is a pipe or
   file and the command line asks for a session or is refused. It starts the same program as a child, marked by
   the environment variable `SURL_MCP_BEHIND_FRONT_DOOR`, and passes the lines through. Only a child process can
   outlive a crash of the real tool. In a terminal, and for `--help` and `--version`, there is no child.
2. **What counts as a failure:** the child cannot be started; it does not answer the first request within 30
   seconds; its answer is not the JSON-RPC response asked for; it ends with an exit code other than 0, a refused
   command line and a missing root included; or it has not ended 30 seconds after its input ended.
3. **Off line, the front door answers itself.** `initialize` succeeds with `instructions` saying that `surl-mcp` is
   off line, why (the child's `Unhandled exception` line, else its last line of standard error), that the client
   works as normal, and how to update or turn it off. `tools/list` is empty, `tools/call` is an `isError` result
   with that text, `ping` answers, other requests get `-32603`. Requests unanswered when the child ended are
   answered the same way. The same text goes to standard error. The child is never started twice in a session.
4. **Three failures in a row** and the front door does not start the child. The count is a file
   `surl-mcp-failures-<hash>.txt` beside the tools-off switch (`%LOCALAPPDATA%\darkfactory`, else
   `~/.local/share/darkfactory`), one per hash of the tool's full version, the client's `clientInfo` name and
   version, `SURL_MCP_ROOT` and the command line, so a change of any of them starts a new count. Deleting the file
   resets it, and the message names it. A session that ends with exit code 0 deletes it. The file starts with
   `format=1`. A file that cannot be read or written counts as no failures.
5. **A newer protocol revision** than `surl-mcp` knows is answered `2025-06-18`, as before (ADR-0103 decision 1);
   the front door adds a note saying so to `instructions` and to standard error.

## Consequences

- A session uses two `surl-mcp` processes.
- The front door cannot help when the executable itself cannot run, such as a missing .NET runtime.
- After the first answer, a hung child is not ended by the front door: tool calls keep ADR-0257's 120 s limit.
- A client that stops `surl-mcp` by killing it leaves the child to end when its input closes.
