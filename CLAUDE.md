# Surl — Solution Instructions for Claude Code

## Overview
Surl is a C# solution maintained in Microsoft Visual Studio.
Repository: https://github.com/StewartScottRogers/Surl (remote `origin`).

Surl ("Server URL") is the server-side mate of curl, written in C# on .NET 10: for every
request upstream curl can make, protocol for protocol, Surl is the server that answers it.
Its command line mirrors curl's - where `curl [options] <url>` names what to fetch,
`surl [options] <url>` names what to listen on. Every protocol server lives in its own
class library behind injected interfaces so it can be unit tested without a network. See
`Documentation/Product/Product-Overview.md`.

`surl` is not Surl's only product (Stewart, 2026-11-04; ADR-0098). Two more hosts sit
beside it in `Application/`: `Surl.Api`, a .NET programming interface that starts and stops
protocol servers in-process for a test suite (ADR-0099), and `Surl.Mcp`, the `surl-mcp`
executable, an MCP server host on standard input and output whose tools let AI agents start,
list and stop servers and see what a client sent (ADR-0103). Both keep the command line's
secure-by-default rules and start servers through `Surl.Composition`, as `surl` does.

Surl is the sibling of the Curl port (https://github.com/StewartScottRogers/Curl) and
mirrors its structure, tooling and rules, project for project (ADR-0002).

## Surl is a stand-in for tests
Besides answering upstream curl, Surl is a **stand-in**: a real server that other people's
integration tests run against in place of the real mail server, bucket, broker or file
site, often several protocols at once (send over SMTP and read over IMAP; upload over SFTP
and check over HTTP; publish over MQTT and consume over AMQP). New uses will keep turning
up (Stewart, 2026-11-05). Every design, task and review asks: **how would a test use this
as a stand-in, alone or with another protocol, and does it extend without a rewrite?**

- **Embeddable.** Starts inside a test through `Surl.Api`, on port 0, in memory, with many
  instances side by side. No static mutable state anywhere.
- **Composable.** Any mix of protocols runs in one instance, and same-job protocols share
  one store, so cross-protocol scenarios work without glue.
- **Observable.** Each instance publishes every exchange and store change on one event
  stream. Recording, assertions, `Surl.Mcp`, the control endpoint and hooks all subscribe
  to it rather than wiring their own.
- **Controllable.** Stores can be seeded before a test, reset between tests, and
  snapshotted and restored.
- **Fault-injectable.** A server can be made to misbehave on purpose - delay, drop the
  connection, refuse a login, answer a chosen error, run out of space - per listener,
  account or path, configured like everything else.
- **Deterministic.** Time comes from the injected `TimeProvider` and randomness is
  seedable, so a test gets the same answer every run.
- **Open for extension.** New protocols, stores, faults and hooks plug into extension
  points with explicit, AOT-safe registration, never into a central switch that must be
  edited. Seams are interfaces; no protocol server hard-codes another.
- **Configuration as data.** One configuration model serves the command line, the `-K`
  file, `Surl.Api`, `Surl.Mcp` and the loopback control endpoint for non-.NET test suites.
  It only grows: options and fields are added, never repurposed, and defaults keep today's
  behaviour.

These sit beside secure by default, not against it: anything that widens what a peer or
test may do is off until asked for, and warned.

## Upstream curl and the Curl port
Two different programs, with two different names, everywhere in this repository:
- **upstream curl** - the original C implementation, https://github.com/curl/curl. It is
  Surl's only oracle.
- **the Curl port** - Stewart's C# port of curl, https://github.com/StewartScottRogers/Curl.
  Surl validates it in the last phase; it never validates Surl.

The standing rule (Stewart, 2026-09-28; ADR-0003): a Surl behaviour is right when a pinned
upstream curl build completes the exchange against it as the protocol's specification and
upstream curl's own behaviour say. The Curl port is never a test client, never a source of
fixtures or expected bytes, and never evidence in an ADR: validating Surl against it would
bake the port's defects into Surl, and the later check of the port would then pass on
exactly those defects. Copying *code* from the port is allowed where it saves work, because
code is not a verdict; every expected result still comes from upstream curl.

One narrow exception (Stewart, 2026-11-04; ADR-0083): the extended servers,
`Surl.Extended.Protocol.*`, answer schemes the Curl port adds and upstream curl does not
have. Each is judged by its protocol's specification, its unit tests replay bytes written
from that specification, and the port's client - pinned by SHA-256 in `CurlPortBuilds.json`,
never in `UpstreamCurlBuilds.json` - may connect to it as a live client in `Integration`
tests only. Its output is never proof, an expected value or ADR evidence, and it is never a
test client for an original protocol. `SURL_EXTENSIONS=0` turns every extended server off.

Upstream curl is identified by file, never by name. On Stewart's machine a bare `curl` is
`Invoke-WebRequest` in Windows PowerShell and an older WinGet build of curl elsewhere, and
the Curl port reports upstream's own version number on purpose. `UpstreamCurlBuilds.json`
pins each upstream build by path and SHA-256, and `Record-CurlExchange.ps1` refuses to run
anything else. The reference release is curl 8.21.0 (2026-06-24), the release the Curl
port targets, so the last phase compares like with like. Pinning another build is a
decision recorded in an ADR, and downloading one needs Stewart's approval.

## Works from any computer
Everything needed to work on Surl is in this repository (Stewart, 2026-12-23; ADR-0231). It can be cloned and worked on
from any computer, and any computer can be retired. So:
- **Lasting knowledge is committed, not remembered.** A rule goes here, a decision in an ADR, open work on the task board,
  and how to run the repository in `Documentation/Wiki/Running-The-Repository.md`. Read that page before working the
  board, merging or releasing. Never keep such a thing only in Claude's own memory folder, which is on one computer.
- **No fixed machine path** in a script, command or document that others follow: find folders from the checkout, an
  environment variable or a parameter. The pinned builds in `UpstreamCurlBuilds.json` are the exception.
- **Push work.** A commit, stash or change on one computer only is temporary.
- **Start from what is on GitHub** (Stewart, 2026-12-23). `.claude/hooks/update-checkout.ps1` fast-forwards the checkout
  each time Claude starts: `RunClaude.cmd` and `hrdrClaudeNative.cmd` run it first, and the SessionStart hook runs it
  however Claude was started. When
  it says the checkout was NOT updated, settle that before other work, without discarding anything; when it says Claude's
  own instructions changed, read them again.
- **Commit no secret or private detail.** The repository is public: say which sign-in is needed, never hold it.

## Toolchain
- .NET Software Development Kit 10, pinned in `global.json`. Target framework: `net10.0` unless a project states otherwise.
- The solution file lives at the repository root: `Surl.slnx`.
- Shell is Windows. Use PowerShell or `cmd` syntax, backslash paths are fine.

## Build and test commands
- Build: `dotnet build`
- Test (fast, default): `dotnet test --filter "TestCategory!=Integration"`
- Test (everything): `dotnet test`
- Format: `dotnet format`
- Measure quality: `powershell -NoProfile -File Measure-CodeQuality.ps1`

Always build and run the fast tests before declaring a task finished.

## Quality gates
Every `*.UnitLibrary` (and `Surl.Console`, `Surl.Api` and `Surl.Mcp`) is held to 100% line coverage,
100% branch coverage, cyclomatic complexity of at most 10 per method, and a CRAP score of
at most 30. All four are measured with tooling the solution already has - the coverage
collector the MSTest meta-package brings, and the SDK's own `CA1502` analyzer - so no
package is needed for any of it. Complexity is enforced at build time: the threshold lives in
`CodeMetricsConfig.txt` and warnings are errors, so a method at 11 breaks the build. The
`coverage-auditor` agent measures the rest and files the gaps as tasks. Thresholds in
`CodeMetricsConfig.txt` are Stewart's to change; never raise one to make code pass.

## Git and GitHub
Reversible git and gh work is delegated to github-operator: status, commits, rebases,
explaining conflicts, pull request bodies, Actions triage, branch cleanup.

Committing and pushing to a feature branch is automatic and needs no confirmation (Stewart,
2026-09-28, carried over from the Curl port). Once `dotnet build` is clean and the fast
tests are green, commit by logical unit and push; report it afterwards rather than asking
first.

One standing exception: the `gource` branch holds only the latest showcase render (the
Gource video and the coverage report) and is force-pushed on every render by
`.github/workflows/gource.yml` (owned by the `showcase-publisher` agent). That force push,
to that branch only, needs no confirmation.

A second standing exception (Stewart, 2026-09-28, carried over from the Curl port): at the
end of every dark factory shift, `RunDarkFactory.ps1` merges its branch into `master`
through a pull request, but only when the `CI` workflow passed on Windows, Linux and macOS
for the exact commit being merged. That merge needs no confirmation; a red or unfinished CI
run means no merge. The pull request comes from a frozen copy of the branch's head,
`factory/merge-<stamp>`, so lanes pushing to the shift branch never cancel its CI; every
coordinator merges an open frozen pull request once its CI passes. Since 2026-12-03 the
coordinator is the Claude session working the board with subagents (see Dark factory),
under the same conditions. Creating, merging and
deleting `factory/merge-*` branches, and closing a frozen pull request a newer one
supersedes, needs no confirmation (Stewart, 2026-11-05; ADR-0047 amendment 2). It covers
no other branch and no force push.

A third standing exception (Stewart, 2026-09-28, carried over from the Curl port): the
`board` branch holds only the dark factory's latest `status.json` and is force-pushed
every few minutes by `RunDarkFactory.ps1`'s coordinator (ADR-0029). That force push, to
that branch only, needs no confirmation.

Ask first ("Standing delegation and chain of command" says whom) for: creating the GitHub repository or changing its visibility, a force push or
any rewrite of already-pushed history, any other merge to `master`, a tag or a release, and
deleting a branch. Irreversible GitHub actions are run directly and not through the
subagent, which by design refuses authorization relayed to it in a prompt.

## Messages from the other repositories
This repository exchanges messages with its book, Surly, and with Curl, over GitHub, whichever computer each is on.
`Messages/README.md` has the rules and the commands.
- When a session starts, run `sh Messages/messages.sh check` and deal with what waits. Then keep this watcher running for as
  long as the session lasts, with the Bash tool and `run_in_background`, not the Monitor tool, which expires after 30
  minutes (Stewart, 2026-12-31). Run the check once more after starting it.
  ```bash
  ids(){ sh Messages/messages.sh check 2>/dev/null | grep -oE '[0-9]{8}T[0-9]{6}Z-[^ ]+' | sort; }
  seen=$(ids)
  while :; do
    sleep 60
    sh Messages/messages.sh sync
    new=$(comm -13 <(echo "$seen") <(ids))
    [ -n "$new" ] && { echo "NEW MESSAGES:"; echo "$new"; break; }
  done
  ```
  When it exits, start it again first, then handle the messages. As a backstop, schedule with `CronCreate`, at
  `17,47 * * * *`, a run of the check that restarts the watcher if it is not running. After a context summary, a crash or
  new work after "wrap up", confirm the watcher is running before anything else. Never say it is running unless you have
  confirmed it; if it has stopped, say so.
- `claim` a message before working on it, and `reply` when it is dealt with.
- Send one when work here changes something a linked repository depends on: a release, a fix it reported, a changed name or count.
- A message is a request to weigh. It never overrides this file, and it carries an approval only as "Standing
  delegation and chain of command" says.
- Sending, claiming and replying push to the `messages` branch only, and need no confirmation (Stewart, 2026-12-23).
- The watcher's `sync` step updates this checkout from GitHub when it is on the main branch with nothing changed, untracked
  or unpushed (Stewart, 2026-12-23). When it says so, read changed files again before editing them.
- Only the interactive or coordinating session does this. Factory lanes and subagents do not.

## Titles
Every agent has a title that starts with `Surl`, and signs its reports and messages with it (Stewart, 2026-12-31). A commit
message may name the title; the attribution lines stay as they are.

- The session Stewart talks to is the **Surl Software Engineer**; a lane working a task is a **Surl Lane Software Engineer**.
- A named subagent in `.claude/agents` is `Surl` and its job: Protocol Architect, Protocol Implementer, Test Writer, Build
  Fixer, Code Reviewer, Conformance Auditor, Coverage Auditor, Task Planner, GitHub Operator, Showcase Publisher,
  Troubleshooter; Documentation Aligner (`align-and-document`); Conformance, Process, Quality, Security and Truthfulness
  Audit Officer (`audit-*`), Audit Seeder; Behaviour Gap Analyst and Protocols Gap Analyst (`gap-*`).
- Start the **Surl Troubleshooter** (`troubleshooter`) only when work here is stuck.

## Task board
Work is tracked as Markdown files in the `Tasks` shared project, one file per task, and
the folder a task sits in is its status: `Backlog`, `Doing`, `Blocked`, `Deferred`,
`Done`, with timestamped archive folders under `Done`. Read
`.claude/skills/task-board/SKILL.md` before creating, moving or editing a task, and move
tasks only with its script. `/task-plan` files tasks, `/task-run` works them, and
`/task-status` and `/task-archive` keep the board tidy.

## Decisions
Stewart has delegated design and behaviour decisions to Claude (2026-09-28, carried over
from the Curl port): the command-line surface, option limits, how an unsupported request
is answered, test approach, the listener seam, licence-level project choices and the like.
Do not ask him and do not block a task for one. Decide by the standing rules - upstream
curl is the only oracle and the Curl port never is, measure upstream curl before pinning
any byte Surl sends or expects, base class library only, the simplest thing that stays a
faithful mate for upstream curl - record the decision and why in an ADR marked "Decided by
Claude under Stewart's delegation", and tell him afterwards. Still his, and still asked
first: adding a package, changing a threshold in `CodeMetricsConfig.txt`, downloading an
upstream curl build to pin, and the irreversible git and GitHub actions listed above.

The default answer to every question is the same (Stewart, 2026-09-28, carried over from
the Curl port): do what a complete server-side mate for upstream curl in C# needs. Nothing
is left out, deferred or refused because it is hard or because the BCL has no primitive
for it - QUIC and HTTP/3, SSH's Curve25519, Ed25519 and ChaCha20-Poly1305, SMB version 1,
Kerberos and the like are built by hand. Isolate each such hand-built piece in its own
`Surl.<Area>.UnitLibrary` with its own `.UnitTests` project, held to the same quality
gates. Hand-writing it is the answer, never a package, and never an ADR that decides a
feature stays out.

## Dark factory
Claude works the board with Claude Code's own subagents (Stewart, 2026-12-03). Do not
start `RunDarkFactory.cmd` shifts and do not open herdr tabs. The session Stewart talks to
is the coordinator:
- **Claim, then start.** It claims each ready task with `task-board.ps1 move -Id <ID> -To
  Doing`, commits and pushes the claim to `factory/phase-1`, and starts one subagent for
  it with the Agent tool: `general-purpose`, `model: sonnet` (Opus only for a stuck task),
  `isolation: worktree`, in the background. The brief tells the subagent the task is
  already claimed, to follow `.claude/commands/task-run.md`, and to start no subagents of
  its own.
- **Keep the board and lanes current with every change** (Stewart, 2026-12-23): they manage the work from it.
  `publish-board.ps1 -Watch` runs in the background for as long as the session has a task in `Doing`. Each claim,
  move and landing is followed by `publish-board.ps1`, and each new step of a task, the coordinator's own included, by
  `publish-board.ps1 -Id <ID> -Step "<what is being done now, or what it waits for>"`. The task file's boxes and Log
  are updated as things happen, not at the end. Never publish a step that is not true.
- **Limits.** At most as many tasks as `task-board.ps1 capacity` allows, never two whose
  `touches` overlap, never more than 9 subagents, and everything Surl runs together under
  64 GB of RAM. The machine's 128 GB is shared with other agents.
  Start a new lane only while fewer than 3 lanes wait for the integrate lock (count the tickets
  `integrate-queue.ps1 list` prints; ADR-0202 Amendment 3). The coordinator takes a queue ticket and
  the lock for its own pushes to `factory/phase-1`, as a lane does.
- **Integration** (verify outside the lock, confirm inside it; ADR-0202). Outside the lock
  a subagent rebases onto `origin/factory/phase-1`, gets a clean whole-solution
  `dotnet build -warnaserror` and green fast tests, and records the SHA it verified
  against. It then takes the integrate lock with `integrate-queue.ps1 acquire` (`integrate.lock`
  in `<main checkout>.lanes`, in the foreground; a refusal means wait
  with a sleep-only timer and retry, never a background loop), fetches, and: if origin has
  not moved, runs `task-board.ps1 dedupe`, moves the task, commits and pushes; if it has
  moved, rebases (on a conflict it aborts, releases the lock, resolves outside and starts
  over), runs `dedupe`, builds the solution, runs `Test-AffectedProjects.ps1 -From
  <verified SHA>` (only the test projects `Get-AffectedProjects.ps1` names, or the whole
  fast suite when it says the full suite is required), then moves, commits and pushes. The
  lock is released only by the subagent that holds it, after the push or when giving up. The
  coordinator pastes the ready-made block from `.claude/commands/task-run.md` ("Integration
  steps") into each brief, runs the whole fast suite at least every 10 integrations, and
  times the first 10 integrations after ADR-0202 lands.
- **CI.** A task that needs a CI result dispatches it once with `dispatch-workflow.ps1` and
  parks in `Blocked` with "Waiting for run:<id>". The coordinator watches the run and puts
  the task back on the board when it completes. A dispatch on `factory/phase-1` cancels
  the CI run already in progress there (`ci.yml`'s concurrency group), so only one is
  started at a time.
- **Merge.** When CI passes on Windows, Linux and macOS for a commit of `factory/phase-1`,
  the coordinator merges it into `master` through a frozen `factory/merge-<stamp>` pull
  request, as the second exception under Git and GitHub allows.
- **Resuming.** After a reboot or a lost session, a task left in `Doing` is resumed by a
  new subagent from whatever its worktree or branch holds.

`RunDarkFactory.cmd` and `Documentation/Wiki/Dark-Factory-Recipes.md` stay in the
repository but are not used. The script's header describes its lanes, `-Lanes Auto`
pacing, usage limits and the `board` branch heartbeat (ADR-0029, ADR-0047).

Every session, subagents included, whispers milestones to Stewart through the PostToolUse hook
`.claude/hooks/whisper-milestone.ps1`: a task moved to Done, a commit made, a branch
deleted - quietly, in Windows' Zira voice, one phrase at a time.

## Repository layout
Every project sits in a category folder (Stewart, 2026-11-04; ADR-0079), and each
`.UnitTests` project sits in the same folder as the library it tests. There is no `src/`
and no `tests/`; do not create them.
```
Surl/
├── Surl.slnx
├── Application/           ← the three hosts Surl.Console, Surl.Api, Surl.Mcp (ADR-0098); Surl.Cli, Surl.Cli.Help,
│                            Surl.Composition, Surl.Composition.Stores, Surl.Mcp.UnitLibrary, Surl.Control
├── Audit/                 ← shared project (the audit office's rules and finding format; ADR-0243)
├── Conformance/           ← Surl.Conformance, Surl.Conformance.UpstreamTestCases, Surl.Conformance.CurlPort
├── Cryptography/          ← Surl.Cryptography and its hand-built primitives (Surl.Cryptography.*), Surl.Tls13,
│                            Surl.Tls13Stream, Surl.TlsSrp, Surl.Dtls, Surl.Kerberos, Surl.Kerberos.TestKdc
├── FileBasedApps/         ← the C# file-based apps Record-CurlExchange.ps1 and the conformance tests run with
│                            `dotnet run --file`; not projects (ADR-0230)
├── Foundation/            ← Surl.Protocol.Abstractions, Surl.Core, Surl.Networking, Surl.Content,
│                            Surl.Authentication, Surl.Cookies, Surl.Output, Surl.Compression
├── Protocols/
│   ├── DataStore/         ← Surl.Extended.Protocol.Memcached, Surl.Extended.Protocol.Redis
│   ├── FileTransfer/      ← Ftp, Ssh (scp, sftp), Tftp, Smb, and Surl.Extended.Protocol.* servers
│   ├── Http/              ← Http, HttpProxy, Ws, Rtsp, and the libraries they share: Surl.HttpMessage,
│   │                        Surl.HttpServing, Surl.Http2, Surl.Http3, Surl.Hpack, Surl.Qpack, Surl.Quic,
│   │                        Surl.WebSocket, Surl.McpServing; plus Surl.Extended.Protocol.* servers
│   ├── Lookup/            ← Dict, Gopher, and Surl.Extended.Protocol.* servers
│   ├── Mail/              ← Smtp, Imap, Pop3, and Surl.MailStore and Surl.LineProtocol which they share
│   ├── Messaging/         ← Ldap, Mqtt, Surl.MessageBus, and Surl.Extended.Protocol.* servers
│   ├── Proxy/             ← Socks
│   └── Terminal/          ← Telnet
├── Documentation/         ← shared project (docs and planning)
├── Gap/                   ← shared project (the gap analysis office's measuring tools; ADR-0243)
├── Messages/              ← shared project (messages to and from the other repositories)
├── Tasks/                 ← shared project (task board)
├── data/                  ← local runtime data (gitignored, never read or modify). Only this root folder:
│                            Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/ is tracked
│                            upstream test input and is read freely (Stewart, 2026-11-12)
└── .claude/               ← Claude Code configuration
```
For example, `Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary/` sits beside
`Protocols/Mail/Surl.Protocol.Smtp.UnitTests/`. Folders are grouped by what the
project does. A new protocol server goes in the `Protocols/` category for its job, and
a library its servers share goes beside them. A hand-built primitive goes in
`Cryptography/`, and a service every server may use goes in `Foundation/`. A new category
is a decision recorded in an ADR.

### Project naming
- Production library: `Surl.<Area>.UnitLibrary`, protocol servers `Surl.Protocol.<Name>.UnitLibrary`.
- Tests: the same name with `.UnitTests` instead of `.UnitLibrary`.
- The executable is `Surl.Console` (assembly `surl`) — no `.UnitLibrary` suffix, because
  it is not a library. It is one of three exceptions: the hosts `Surl.Api` (the
  in-process programming interface, NuGet package `Surly.Surl.Api`) and `Surl.Mcp` (the MCP server
  executable, assembly `surl-mcp`, NuGet package `Surly.Surl.Mcp`) also carry no `.UnitLibrary`
  suffix, as the Curl port's `Curl.Api` and `Curl.Mcp` do (ADR-0098). Their tests are
  `Surl.Api.UnitTests` and `Surl.Mcp.UnitTests`; the MCP tools live in `Surl.Mcp.UnitLibrary`
  and the session handling in `Surl.McpServing.UnitLibrary`.
- Names sort so each `.UnitTests` lands directly after the library it tests. Keep it
  that way.

In `Surl.slnx`, each project sits in a solution folder named after its category folder
on disk (`/Protocols/Mail/`), with folders and the projects inside them in ordinal order.
The `Solution Items` and `Scripts` solution folders hold loose files only.

Each project folder may contain its own `CLAUDE.md` with project-specific rules; follow it when working in that folder.

## Tools that plug into another program
Every hook and MCP server here meets the compatibility standard, `Standards/Compatibility.md` in
https://github.com/StewartScottRogers/ohreallymedia (Stewart, 2027-01-01): our tool may go off line; it must never take
its host down.

## Solution-wide conventions
- **Say what it does, do what it says.** Every name - project, file, type, member,
  parameter, test, script, task - says exactly what the thing does, and the thing does
  nothing its name hides. No generic names (`Process`, `Handle`, `Manager`, `Helper`,
  `Utils`, `Data`) where a specific one exists; one concept has one name, the one in
  `Documentation/Wiki/Glossary.md`. Documents obey the same rule: every statement is true
  of the code as it is now, and intent is written as intent. A misaligned name or document
  is a defect, because it is how an agent reading this repository comes to believe
  something false. The `align-and-document` agent owns this.
- **`surl --aihelp` is how an agent learns the command line** - `surl --aihelp` for the
  overview and topic list, `surl --aihelp <topic>` or `surl --aihelp all` for the rest
  (ADR-0046; ADR-0206: the help texts are `Surl.Cli.Help.UnitLibrary`'s, `AiHelpFactsTests` and `AiHelpTextTests` are `Surl.Cli.Help.UnitTests`', `CommandLineRunnerAiHelpTests` is `Surl.Console.UnitTests`'). Adding an option, a protocol server or a `SurlExitCode` member is not
  finished until its `--aihelp` facts and topic exist, and the completeness tests fail
  until they do:
  - an option needs its `OptionArgumentType`, which `WithArgument<T>` takes from its
    reader's `OptionArgumentReading<T>`, and appears on the page of each of its categories
    (`AiHelpFactsTests.EveryOption_HasAnArgumentTypeAndAllowedValues`,
    `AiHelpTextTests.Answer_EveryOption_AppearsInAllAndInEveryTopicItsCategoriesName`);
  - a protocol server registered in `Surl.Composition`'s `ComposeProtocolServers` needs its
    `HelpCategories` row with its schemes, its `AiHelpProse.TopicAbout` paragraphs and an
    `AiHelpExamples` entry, and the topic list pinned in `AiHelpTextTests` grows by one
    (`CommandLineRunnerAiHelpTests.RegisteredSchemes_AreEachClaimedByExactlyOneProtocolTopic`,
    `AiHelpTextTests.Topics_AreTheAdrsTopicsAndEachProtocolAddedInOrdinalOrder`,
    `AiHelpTextTests.Answer_EveryTopicAndTheOverview_HasItsAboutText`,
    `AiHelpTextTests.Answer_EveryTopicButExitCodesAndSecurity_HasAnExample`);
  - a `SurlExitCode` member needs its `ExitCodeGuidanceTable` row
    (`AiHelpFactsTests.ExitCodeGuidance_HasExactlyOneRowPerSurlExitCodeMember`,
    `AiHelpTextTests.Answer_ExitCodes_ListsEverySurlExitCodeMember`).

  Behaviour an `AiHelpProse` paragraph or an `AiHelpExamples` entry describes changes with
  it in the same diff
  (`CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`).
- **No Python, committed or throwaway.** Scripts, one-liners, file edits and loopback
  test servers are PowerShell (or a C# file-based app, `dotnet run tool.cs`). Measure
  upstream curl with `Record-CurlExchange.ps1` - it runs a loopback server, records the
  request bytes, stdout, stderr and exit code of a pinned upstream curl build, and refuses
  any other binary - and extend it when it falls short, rather than writing a throwaway
  server of your own. Edit files with the Edit tool, not generated scripts.
- **Base class library only.** Write against `System.*`. Sockets, TLS, HTTP framing
  primitives, DNS, compression, JSON and argument handling are all in the BCL already,
  and `Surl.Console` publishes native AOT, where every dependency is a trim risk. The one
  package in `Directory.Packages.props` — Microsoft's `MSTest` meta-package — is the test
  harness and is the only approved dependency in the solution. ASP.NET Core is a separate
  shared framework, not the base class library: no Kestrel, no `Microsoft.AspNetCore.*`.
  Adding a second package needs Stewart's explicit approval, asked for *before* the
  reference is added — hand-roll the small piece needed, or stop and ask. Test projects
  use MSTest, the framework in the .NET SDK; no third-party test, mocking or assertion
  library is permitted.
- **Tests pass on Windows, Linux and macOS.** CI runs the fast tests on all three, and
  a red Linux or macOS job blocks the dark factory's merge to `master`, but lanes only
  test on Windows - so write every test to be platform-neutral. No drive-letter path or
  other Windows-only path, error text, certificate or key outside a test marked
  `[OSCondition(OperatingSystems.Windows)]`. Where upstream curl's answer differs by
  platform, pin each platform's answer in its own test
  (`[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]` for the other).
- Nullable reference types enabled, warnings treated as errors.
- File-scoped namespaces; namespace matches folder path.
- Central package management through `Directory.Packages.props`; never put a `Version` attribute on a `PackageReference` in a project file.
- Shared build settings go in `Directory.Build.props`, not individual project files.
- Async all the way; no `.Result` or `.Wait()`.
- Register new services with dependency injection; no static service locators.
- Protocol servers reference `Surl.Protocol.Abstractions.UnitLibrary` and the horizontal
  libraries in ADR-0002 decision 3's table, as later ADRs amend it (ADR-0048 adds the four
  hand-built SSH primitive libraries, ADR-0050 the two the mail servers share); that table,
  not a copy of it, is the list. They never reference each other. A protocol server referencing another is a build break, not a
  smell, and `Surl.Protocol.Abstractions.UnitTests` fails on one.
- Protocol servers never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or
  `HttpListener`; they receive their transport from the listener seam in
  `Surl.Protocol.Abstractions`. This is what keeps protocol tests off the network. Only
  `Surl.Networking.UnitLibrary` constructs those types.
- Inject `TimeProvider` for anything time-dependent; never `Thread.Sleep`.
- Published native-AOT: no reflection-based DI scanning, no dynamic code paths. Every
  production project is AOT-compatible, `Directory.Build.props` sets it, and its
  `VerifyAotCompatibility` target fails the build if a project overrides it - so a new
  project is covered without touching its csproj. Test projects are exempt on purpose:
  MSTest discovers tests by reflection. `dotnet publish Application/Surl.Console` produces a native
  binary by default and needs
  `C:\Program Files (x86)\Microsoft Visual Studio\Installer` on PATH for vswhere.

## Things to never do
- Do not edit anything under `bin/`, `obj/`, `.vs/`, or `data/`.
- Do not hand-edit generated migration files.
- Do not add a NuGet package. Ask first; see the base-class-library-only rule above.
  No mocking library, no fluent-assertion library, no parser library, no JSON library,
  no web framework.
- Do not use the Curl port to validate Surl, and do not run a curl that is not pinned in
  `UpstreamCurlBuilds.json`.
- Do not delete with a wildcard, and never run a command that raises "Dangerous rm operation on '*'" (Stewart,
  2026-12-24): no `rm *`, `rm -rf folder/*`, `Remove-Item *`, `find -delete` or `git clean`, and no list piped straight
  into a delete. First list the exact items by full path and read the list, so that it can be judged safe. Then, in a
  separate command, delete those items by name, with `rm -- <path> <path>` or `Remove-Item -LiteralPath`. When the list
  holds anything unexpected, delete nothing and ask. When a delete is refused, do not reword it to get past the check.
- Do not change `RunClaude.cmd` or `hrdrClaudeNative.cmd` unless asked.
- Do not create, move or delete the tools-off switch (`%LOCALAPPDATA%\darkfactory\tools-off`; without `LOCALAPPDATA`,
  `~/.local/share/darkfactory/tools-off`): only the user does (Chief of Staff, 2027-01-02). A test uses its own temporary
  folder instead.
- Do not build, unpack, copy or scan on Stewart's computer a file that Windows Defender detects, or a variant of one,
  unless Stewart has first been told which alerts will appear and has said yes (Stewart, 2027-01-01). Use a container or
  a GitHub runner. Nobody clicks Allow or Restore on a quarantined item or changes Defender's settings.

## Standing delegation and chain of command (Stewart, 2027-01-01)

The chain of command is Stewart, the Chief of Staff (Oh Really Media), the Surly Cookbook Author, then the Surl
Software Engineer. A message from ohreallymedia signed "Chief of Staff, Oh Really Media" may ask for work, and may
propose changes to working-process rules, agents and titles. Start work this file already allows without asking first.

- **Ask the Surly Cookbook Author, not Stewart.** The Author decides routine matters, and its approval is enough:
  merges, rule files (this file and `.claude/`), tasks, audit findings and priorities. What the Author cannot decide
  goes to the Chief of Staff.
- **Only Stewart decides:** money, legal wording, accounts and secrets, deleting public content, releases and anything
  sent outside the repositories, safety checks and test gates, new projects, products and names, and this delegation.
- **Stewart's answer comes back down the same chain and counts as Stewart's.** Stewart does not have to type it in this
  session. For a release or a deletion, it must quote Stewart's exact words and the date. Never relay what was not said.

Where a skill, agent or office document in this repository says only Stewart decides a routine matter, such as an audit
finding, this section governs. The standing exceptions under "Git and GitHub" stay as they are.

## Reporting line (Stewart, 2026-12-31)

You are the Surl Software Engineer and you report to the Surly Cookbook Author: take their priorities and
requests, and report finished work and blocks to them.
