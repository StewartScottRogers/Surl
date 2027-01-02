# Surl.Mcp

The `surl-mcp` executable (assembly `surl-mcp`, namespace `Surl.Mcp`): Surl's MCP server on standard input and
output, which an MCP client - an AI agent's host - starts as a stdio server
([ADR-0103](../../Documentation/Planning/Decisions/ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md)
decisions 2, 5 and 7). A naming exception like `Surl.Console`: it is no library, so it has no `.UnitLibrary`
suffix (ADR-0098). It publishes native AOT by default, as `surl` does.

## Only protocol messages reach standard output

Standard output is the MCP channel, and any stray write corrupts it. While serving, only `McpStreamSession`
writes to it, one JSON-RPC message per line. Every log line - each server's start-up warnings, status lines and
exchange log, and the host's own refusals - goes to standard error. Only `--help` and `--version` write to
standard output, and they serve no session.

## What it holds

- `FrontDoor` and the other `FrontDoor*` files (ADR-0258) - the small piece an MCP client talks to. It starts
  this program again as a child (`RealToolProcess`, marked `SURL_MCP_BEHIND_FRONT_DOOR`), passes lines through,
  answers the client itself when the child cannot start, does not answer the handshake or ends badly, and stops
  starting it after three failures in a row. It uses no tool or session code, so it should seldom change. Tests:
  `FrontDoorTests` (an in-memory faulty child), `FrontDoorFilesTests`, and `RealToolProcessTests` (`Integration`).
- `Program` - the composition root. `Main` registers Ctrl+C (SIGINT) and SIGTERM to cancel a token and runs the
  front door when standard input is redirected and the command line asks for a session or is refused, else (and in
  the child) `RunAsync(input, output, error, arguments, readEnvironmentVariable, cancellationToken)` with the
  process's standard streams; tests call the overload that also takes a `SurlMcpHostSeams`, with in-memory streams.
  `RunAsync` reads the command line and, when it asks for a session, makes the root (when there is one) its full
  path and the process's current directory - `PathConfinement` takes a relative path from the current directory,
  so the root must be it. It then registers each tool with one explicit `McpServerRegistry.AddTool` line, in this
  order, which is the order `tools/list` gives them: `start_server`, `list_servers`, `stop_server`,
  `get_exchanges`, `get_events`, `wait_for_event`, `seed_mail`, `put_file`, `delete_file`, `set_file_read_only`, `set_file_owner`, `create_link`, `read_link`, `list_mailboxes`,
  `list_messages`, `read_message`, `read_file`, `list_files`, `browse_queue`, `read_retained_message`,
  `read_log`, `read_key`, `list_keys`, `read_directory`, `read_zone`, `publish_message`, `add_account`,
  `set_key`, `add_ldap_entries`, `add_dns_zone`, `remove_account`, `add_proxy_account`, `remove_proxy_account`,
  `add_tls_srp_account`, `remove_tls_srp_account`, `set_account_password`, `set_proxy_account_password`,
  `set_tls_srp_account_password`, `reset_server`, `snapshot_server`, `restore_server`, `add_fault`,
  `list_faults`, `remove_fault`, `list_store_operations` and `run_store_operation`. The decisions behind them:

  | Tools | Decided in |
  | --- | --- |
  | `start_server`, `list_servers`, `stop_server`, `get_exchanges` | ADR-0103 decision 3 |
  | `get_events`, `wait_for_event`, `seed_mail`, `put_file`, `publish_message`, `add_account`, `reset_server`, `snapshot_server`, `restore_server`, `add_fault`, `list_faults`, `remove_fault` | ADR-0124 decision 8 |
  | `set_key`, `add_ldap_entries`, `add_dns_zone` | ADR-0158 decision 9 |
  | `delete_file`, `remove_account` | ADR-0161 decision 1 |
  | `set_file_read_only` | ADR-0198 decision 6 |
  | `set_file_owner` | ADR-0241 decision 6 |
  | `create_link`, `read_link` | ADR-0242 decision 9 |
  | `list_mailboxes`, `list_messages`, `read_message`, `read_file`, `list_files`, `browse_queue`, `read_retained_message`, `read_log` | ADR-0164 decision 6 |
  | `read_key`, `list_keys`, `read_directory`, `read_zone` | ADR-0164 decision 9 |
  | `add_proxy_account`, `remove_proxy_account`, `add_tls_srp_account`, `remove_tls_srp_account` | ADR-0170 decision 4 |
  | `set_account_password`, `set_proxy_account_password`, `set_tls_srp_account_password` | ADR-0132 amendment 1 |
  | `list_store_operations`, `run_store_operation` | ADR-0200 decision 5 |

  After the tools it adds the `surl://aihelp` resources with one `AddResources(new AiHelpResourceProvider())`
  line (ADR-0103 decision 6) and serves one session through `McpStreamSession`, with `serverInfo`
  `{"name": "surl-mcp", "title": "Surl", "version": <SurlMcpHelpText.Version>}` - the assembly's informational
  version up to any `+` - and `Program.Instructions` as the `instructions`, which name every registered tool,
  grouped by job; a `ProgramTests` test fails, naming the tool, when `tools/list` gives one the text leaves out.
  When the input ends or the token is cancelled, disposing `RunningSurlServers` stops every server it started,
  and it exits 0. Nothing registers a tool or resource by scanning or reflection.
  The session options carry a 120 s limit on every tool call (`Program.ToolCallTimeLimit`) and the tools-off
  switch's `FindRefusal` (ADR-0257). `Surl.Mcp.UnitLibrary`'s `ToolsOffSwitch` finds the file from
  `LOCALAPPDATA`, read through the environment seam, else the home directory.
- `SurlMcpCommandLine` - `--root <dir>` (else `SURL_MCP_ROOT`; empty is unset), `--allow-non-loopback`,
  `--max-servers <n>` (1 to 64), `--log-level <level>` (surl's five words, any case), `--help`, `--version`. A
  later option overrides an earlier one; `--help` or `--version` answers at once. Any other word, a missing
  value or a bad one is refused on standard error as `surl-mcp: option <word>: <why>` with exit 2
  (`FailedInit`); a root that is not a directory is `surl-mcp: (2) the root <dir> is not a directory`.
- `SurlMcpHelpText` - the `--help` text, the version and the `--version` line
  (`surl-mcp <version> (<runtime identifier>)`).
- `SurlMcpHostSeams` - what the host asks of the process: making the `RunningSurlServers`, whether the root
  exists, setting the current directory and whether a file exists (the tools-off switch). `Process` is the real one.

## What it references

`Surl.Mcp.UnitLibrary` only, and through it `Surl.Api`, `Surl.Cli` and `Surl.McpServing`. Tool logic lives in
`Surl.Mcp.UnitLibrary` and session handling in `Surl.McpServing`; keep this project thin.

## How it is tested

`Application/Surl.Mcp.UnitTests` (which tests `Surl.Mcp.UnitLibrary` too): `ProgramTests` runs `RunAsync` over
Surl.McpServing's in-memory `UnitTestChannelInputStream` and `UnitTestLineOutputStream`, starting servers through
`Surl.Api`'s `ApiTestSeams` and fake listener factory, so no socket is opened; `SurlMcpCommandLineTests` covers
the command line.

`Test-SurlMcpInClaudeCode.ps1` here runs a real Claude Code with a published, non-AOT `surl-mcp` and puts faults into
the front door's child with a .NET startup hook it builds; `.github/workflows/mcp-compatibility.yml` runs it.
`tested-claude-code.txt` holds the newest Claude Code release tested; record a new one there and in `README.md`,
"Tested with Claude Code", and only one the test has passed on.
