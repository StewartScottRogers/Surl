# ADR-0217 — How Surl listens on a Windows named pipe

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2692, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8).
- **Builds on:** [ADR-0094](ADR-0094-how-surl-listens-on-a-unix-domain-socket.md) (the model: one listen URL on a local
  stream endpoint), [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (decision 3: a
  named pipe is a `Surl.Networking` transport option, not an extended server), [ADR-0004](ADR-0004-the-listener-seam-and-the-exchange-context.md)
  (the listener seam), [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) (the connection limits),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (the stand-in), [ADR-0099](ADR-0099-one-server-composition-for-surl-and-surl-api-and-surl-apis-programming-interface.md)
  and [ADR-0103](ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md) (the hosts).
- **Amends:** ADR-0006 section 1 in the same way ADR-0094 did: `--max-connections-per-address` counts IP peers only, so it
  does not apply to a named pipe listener (decision 6).
- **Acted on by:** BL-2836 (contract types), BL-2837 (`Surl.Networking`), BL-2838 (`Surl.Cli`), BL-2839 (composition and `Surl.Api`),
  BL-2840 (`start_server`), BL-2841 (Windows integration tests) (decision 10).

## Context

Upstream curl 8.21.0 (reference build in `UpstreamCurlBuilds.json`, SHA-256 `0E773709...8778`, `--help all` read 2026-12-11)
connects through a local stream endpoint with `--unix-socket <path>` and, on Linux, `--abstract-unix-socket <name>`. It has no
named-pipe option. So, as ADR-0210 decision 3 says, the pipe transport is a feature only the Curl port's client has, and this
ADR is kind C of ADR-0210: no oracle in upstream curl, judged by the specification.

The specification is Microsoft's named pipe documentation: `CreateNamedPipe` (`PIPE_ACCESS_DUPLEX`, `PIPE_TYPE_BYTE`,
`PIPE_REJECT_REMOTE_CLIENTS`, `FILE_FLAG_FIRST_PIPE_INSTANCE`, the security attributes), the pipe namespace
`\\.\pipe\<name>` (a name of 1 to 256 characters, any but a backslash; matched without regard to case), and how a server serves many
clients by creating one pipe *instance* per client. It was read from memory of that documentation, not fetched in this task; the
fast tests and the Windows-only integration tests below are what pin it. The HTTP carried on the pipe is the HTTP server's,
already measured against upstream curl over TCP. Nothing here is validated by running the Curl port.

What exists to copy: `--unix-socket` (`UnixSocketCombination` in `Surl.Cli`, `UnixSocketConnectionListener` and
`UnixSocketBindRules` in `Surl.Networking`, `ListenUrl.UnixSocket`, `UnnamedUnixSocketPeer`).

The stand-in need (ADR-0124): a test of a client that talks HTTP over a Windows named pipe (the Docker engine style
`npipe:////./pipe/<name>`) starts the server in process, on a pipe it did not have to name, many instances side by side, and reads
what the client sent from the event stream.

## Decision

1. **The option.** `--named-pipe <name>`, one value, read like `--unix-socket`; the last one given wins. `<name>` is the pipe's
   name in the pipe namespace, written bare (`surl-test`) or in full (`\\.\pipe\surl-test`; the prefix is removed, matched without regard
   to case). It is refused (`FailedInit`, exit 2, `option --named-pipe: <reason>`, with the try-help line, as every option
   refusal is) when it is empty, longer than 256 characters, or holds a `\` after the prefix, a `/` or a control character. Its
   `OptionArgumentType` is a name, and it is in the `listen-urls` category (and `security`, as `--unix-socket` is).
2. **A port-0 name.** The name `*` asks `surl` to choose one, as port 0 asks for an ephemeral port: `surl-<32 hexadecimal digits>`,
   drawn from the instance's seedable random source (ADR-0124's determinism: with a seed, the same name each run), and bound with
   decision 5's first-instance rule so a collision is retried a few times and then refused as an in-use name. The chosen name is what
   decision 7 reports. A test that starts many instances side by side uses `*`.
3. **Which listen URLs it pairs with.** The same as `--unix-socket`, by the same rules, in one shared check: exactly one listen URL,
   and a scheme that listens on a stream (every one but `tftp`, `coap`, `coaps` and `dns`, with `--http3` refused for the same reason).
   `-x`/`--proxy` listen URLs are refused (`cannot be used with --proxy`), as `--unix-socket` refuses them. It may not be given with `--unix-socket`
   or `--abstract-unix-socket` (`FailedInit`, `option --named-pipe: cannot be used with --unix-socket`), because one listen URL has one endpoint.
   HTTP is the first server served; the others are served as ADR-0094 serves them, as each one's task allows, with the list of those
   not yet served kept in the `listen-urls` topic as the Unix socket's is. The listen URL's host and port are what the `Host` header
   and the status line say (`http://localhost/`), as with `--unix-socket`; they bind nothing.
4. **Every other operating system is refused, at the bind.** On Linux and macOS .NET's `NamedPipeServerStream` is a Unix domain
   socket in a file named `CoreFxPipe_<name>` in the temporary folder, which only .NET clients can find and which has none of
   `CreateNamedPipe`'s security. Serving it would let a test pass on Linux and say nothing about Windows, and the user who wants a
   local endpoint there has `--unix-socket`. So the option is *read* on every platform (the refusals of decisions 1 and 3 hold everywhere, so a
   test of them passes everywhere) but a bind off Windows is refused with `SurlExitCode.BindFailed` (45) and
   `(45) Windows named pipes exist only on Windows`, as `--abstract-unix-socket` off Linux is. `NamedPipeBindRules` in `Surl.Networking`
   takes `isWindows` as a parameter, so the fast tests cover the arm on any platform; only the listener itself needs Windows.
5. **A name in use.** The first instance is created with `PipeOptions.FirstPipeInstance` (`FILE_FLAG_FIRST_PIPE_INSTANCE`), so a
   pipe that already exists, whoever made it, is refused: `(45) Could not bind \\.\pipe\<name>: the pipe exists already`, the
   `ListenerBindFailure.AddressInUse` member. `surl` never connects to a pipe to see whether it is alive.
6. **Security descriptor and remote access.** Current user only, as secure by default requires: the pipe is created with
   `PipeOptions.CurrentUserOnly`, which gives the pipe a DACL granting access to the current user's SID alone (no `Everyone`, no
   `Anonymous`), and `PIPE_REJECT_REMOTE_CLIENTS`, so the SMB route to `\\<host>\pipe\<name>` is closed. A listener that must
   serve another account would be a loosening; none is offered now. It would be a new option, off until asked and warned, in an
   amendment to this ADR (configuration only grows: nothing here is repurposed). The Windows integration test reads the DACL back and
   asserts it grants only the creator's SID.
7. **What is shown.** The pipe is named in curl-style words, `npipe:////./pipe/<name>` (the form Docker's tooling writes):
   - the **status line** is `Listening on http://localhost:80/ over npipe:////./pipe/<name>`, beside the Unix socket's
     `over unix://<path>`; the surl-mcp and Surl.Api start logs use the same line;
   - **`BoundUrls`** holds the listen URL's own `Uri` (`http://localhost/`), as it does for a Unix socket, because it is what a client
     puts in its request; the pipe itself is the new `SurlServer.BoundNamedPipe` (string, `\\.\pipe\<name>`, with a `*` resolved) and
     `start_server`'s result gains `named_pipe`, the same string, so the one thing a test must learn - where to connect - is a
     property, not a parse of the status line;
   - **the client's address** in the event stream and the exchange context is a new `NamedPipePeer : EndPoint` in `Surl.Protocol.Abstractions`,
     as `UnnamedUnixSocketPeer` is, whose `ToString()` is `npipe:<name>` (the pipe the client came in on; the client's process is
     never read, because a pipe has no peer address and reading its user name needs the client to have written first and impersonates it).
     `ExchangeContext`'s `RemoteEndPoint` is that peer; local-address tests (FTP's data-connection check among them) treat it as
     local, as they treat a Unix peer.
8. **How many instances are served at once.** The listener keeps exactly one instance waiting in `WaitForConnectionAsync`; when a client
   connects, the next instance is created before the connected one is handed to the server, so a second client never finds the pipe
   busy. Instances are created with `NamedPipeServerStream.MaxAllowedServerInstances` (the system's own ceiling, 255 on Windows). The
   ADR-0006 limits apply as they do to any listener: `--max-connections` (default 1024) counts a pipe connection with the others, and a
   connection past the limit is accepted, answered as the server answers a limit (HTTP: `503`) and closed. The pipe's own ceiling is
   lower than that default, so when the system refuses to create the next waiting instance the listener stops accepting until a
   connection closes, as ADR-0006 says to do when a limit is reached, and clients wait meanwhile in the pipe's busy state. Every
   timeout (`--idle-timeout`, `--max-time`, the header and body limits) holds as on TCP. `--max-connections-per-address` does not
   apply: a pipe client has no IP address (as ADR-0094 decided for a Unix socket). A test that needs more concurrent connections
   than the pipe allows uses TCP.
9. **The pipe is Surl's own to remove.** It disappears when the last instance closes, which is the server's shutdown; nothing is left
   behind and nothing is deleted. `SURL_EXTENSIONS=0` does not affect it (ADR-0210 decision 3), and the Curl port is never its client in a unit test.
   The port's client may connect to it as a live client in an `Integration` test only (ADR-0083's exception), and its output
   is not proof; the tests that prove the transport are written from the specification and use `NamedPipeClientStream`.
10. **Where it lives, and the tasks.**
    - **Abstractions:** `NamedPipeAddress` (the validated name; a sibling of `UnixSocketAddress`), `ListenUrl.NamedPipe`, `NamedPipePeer`, and the
      `ListenerBindFailure` members `NamedPipeUnsupported` and `NamedPipeNameInvalid`.
    - **`Surl.Networking`:** `NamedPipeBindRules` and `NamedPipeConnectionListener` (the only code that constructs a `NamedPipeServerStream`,
      as only it constructs a `Socket`); it implements the listener seam, so no protocol server changes.
    - **`Surl.Cli`:** the option and the shared stream-endpoint check, with `--aihelp` facts and prose in the `listen-urls` topic
      (an `AiHelpExamples` entry that is refused off Windows, with exit code 45, and one that shows the `*` name).
    - **`Surl.Composition`, `Surl.Api`, `Surl.Mcp`:** `SurlServerOptions.NamedPipe` (`string?`, the same grammar as the option, `*` for a chosen name,
      null by default; refused together with `UnixSocket`/`--unix-socket` in `AdditionalArguments`), `SurlServer.BoundNamedPipe`, and, in
      `surl-mcp`, `start_server`'s reach below.
    - **`start_server`'s reach:** `start_server` takes `--named-pipe` as it takes `--unix-socket`: the pipe is **local**, because the DACL of decision 6
      lets only the user running `surl-mcp` open it and remote clients are rejected, so `StartServerSafetyCheck`'s loopback rule treats a pipe listener as
      loopback (the listen URL's host is `localhost` as always). A fixed name is refused unless the host settings allow it; `*` and names under
      the prefix `surl-` are accepted, because a name is the one thing outside the host's path confinement (`PathConfinement` covers files) that an agent
      could use to shadow another program's pipe, and `FirstPipeInstance` already refuses an existing one.
    - **Tests:** fast tests for the option, `NamedPipeBindRules` and the combination on every platform; `[OSCondition(OperatingSystems.Windows)]` tests for the real listener
      (HTTP exchange over `NamedPipeClientStream`, the DACL read back, a second `surl` refused, 20 side-by-side instances on `*`); the non-Windows arm
      pinned by `[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]` (bind refused, exit 45).

## Consequences

- A test suite on Windows can test a named-pipe client against a real server, in memory-sized setup, with a pipe name it never had to invent
  and an event stream showing the exchange.
- Linux and macOS suites get a clear refusal rather than a quiet Unix socket, so a pipe test is never green for the wrong reason; the cost is that a
  cross-platform suite must pick the endpoint per platform (a `*` pipe on Windows, `--unix-socket` elsewhere).
- The listener seam is unchanged; only `Surl.Networking` knows about pipes.
- The pipe is judged by the specification, so the first proof is in Windows-only tests; Linux and macOS CI cover the option, the refusals and the bind rules.

## Alternatives considered

- **Allow it on Linux and macOS as a Unix socket.** Rejected (decision 4): it is not a Windows pipe and nobody but .NET could connect.
- **A pipe as a new extended server.** Rejected by ADR-0210 decision 3: it is a transport, like `--unix-socket`, and every stream protocol should be able to use it.
- **A `npipe:` listen URL scheme instead of an option.** Rejected: the scheme would name the transport and hide the protocol, and
  `--unix-socket`'s option form already says "this protocol, on that endpoint".
- **Everyone-readable by default, for convenience.** Rejected: secure by default (decision 6).
- **A per-pipe instance limit of its own.** Rejected: one limit, `--max-connections`, as for every listener.

## Amendment 1 (2026-12-11): whom `CurrentUserOnly` admits

Decided by Claude under Stewart's delegation. Decision 6 says `PipeOptions.CurrentUserOnly` grants "the current user's SID alone".
That is true only for a process that is not elevated. .NET grants the process token's owner, and an elevated administrator's token
is owned by `BUILTIN\Administrators` (S-1-5-32-544), so an elevated `surl` admits any elevated administrator of the machine. CI
showed it: the Windows runner is elevated, and BL-2693's test read back S-1-5-32-544 where it expected the user's SID.

Decision 6 stands, read as "the process token's owner alone": no `Everyone`, no `Anonymous`, no remote clients, and nothing wider than
what the account running `surl` already holds. Narrowing an elevated pipe to the user's own SID would need an explicit
`PipeSecurity`; it is not offered now, and anyone who needs it files a task. The Windows test asserts the token's owner, and
`Surl.Networking`'s `CLAUDE.md` and `NamedPipeConnectionListener`'s remarks say the same.

## Amendment 2 (2026-12-12): help category and the two examples, decided in BL-2839

Decided by Claude under Stewart's delegation.

- **Help category.** `--named-pipe` stays in the `surl` category alone, as `--unix-socket` is; decision 1's "and `security`" is not done, for
  neither option. The pipe's current-user-only rule is written in the `listen-urls` topic, where a reader looks for it, and the
  `security` topic stays about what widens what a peer may do.
- **Examples.** `AiHelpExamples` has "Serve HTTP on a Windows named pipe" (`--named-pipe surl-test`, the status line over
  `npipe:////./pipe/surl-test`) and the refusal beside `--unix-socket`. Decision 10's other two - the exit 45 refusal off
  Windows and the `*` name - are in the `listen-urls` prose instead: every example runs in `CommandLineRunnerAiHelpTests` over
  a fake listener factory on every platform, which binds no pipe, so it can neither refuse off Windows nor choose a name, and an
  example that did not run as shown would be untrue. The refusal is pinned by `CommandLineRunnerNamedPipeTests` (off Windows) and
  `FormatBindFailure_NamedPipe_*`; the `*` name by `SurlServerTests.NamedPipe.cs` (Windows).
- **Surl.Api.** `SurlServerOptions.NamedPipe` is composed as `--named-pipe`; `SurlServer.BoundNamedPipe` is the pipe's full name from the bound listen URLs.

## Amendment 3 (2026-12-12): what `start_server` does with a pipe, decided in BL-2840

Decided by Claude under Stewart's delegation.

- **"Unless the host settings allow it"** (decision 10) is `--allow-non-loopback`, the one host setting that widens what an agent may reach, as it is for a
  non-loopback listen URL, a forwarding destination and a proxy origin. `StartServerSafetyCheck.FindNamedPipeRefusal` accepts `*` and any name starting
  `surl-` (compared without regard to case, as the pipe namespace is; the `\\.\pipe\` prefix is already removed by the parser) and refuses the rest as
  `the pipe name <name> is not * or under surl-; only whoever starts surl-mcp can allow it, with --allow-non-loopback`.
- **Local.** `StartServerSafetyCheck.IsLocal` is true for a listen URL with a `NamedPipe`, whatever its host, because the pipe admits only the process
  token's owner (amendment 1) and rejects remote clients.
- **`named_pipe`.** `start_server` and `list_servers` write `named_pipe` (`SurlServer.BoundNamedPipe`) for a server on a pipe and leave it out for any other.
