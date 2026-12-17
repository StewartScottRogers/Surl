# ADR-0206 — Composition stores, Cli help and the conformance runners get their own projects

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2551, from
  `Documentation/Planning/Project-Split-Plan.md` (sections 1.2, 2.2, 3 item C0, 5 and 5a). Stewart approved the plan and gave
  the go on 2026-12-10.
- **Amends:** [ADR-0099](ADR-0099-one-server-composition-for-surl-and-surl-api-and-surl-apis-programming-interface.md)
  decision 11 (the composition roots are `Surl.Composition`, `Surl.Api`, `Surl.Mcp` and `Surl.Console`: `Surl.Composition.Stores`
  joins them) and decision 1 (`Surl.Composition` is no longer the one place the stores are composed), and
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decision 2's composer wording (`Surl.Composition` "holds the composed
  content store, mail store, message bus ..."; the stores' registry and facade now live in `Surl.Composition.Stores`).
- **Does not amend:** [ADR-0079](ADR-0079-projects-are-grouped-in-category-folders.md) (no new category folder) or
  [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3's table (none of the new projects is a horizontal library
  a protocol server may reference).
- **Builds on:** [ADR-0098](ADR-0098-surl-api-and-surl-mcp-join-surl-as-products.md) (three hosts),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (the store extension point),
  [ADR-0083](ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md) (the Curl port is never evidence),
  [ADR-0202](ADR-0202-integrate-with-a-short-lock-verify-outside-confirm-inside.md) (short lock).

## Context

Measured in the plan (sections 1.2 and 5a): with the lock short, how many tasks run at once is the next constraint.
`Surl.Composition.UnitLibrary` and its tests keep a task out of a wave more often than any other path (551 times on the board
at 39914f4db); of the 87 Composition tasks since BL-1900, 78 name no protocol project and 51 are store work. The library has 48
outgoing references. Simulated tasks per wave: 6.94 today, 7.77 with the stores split out, 8.06 with doc and test naming (N3).
Help text edits rebuild and retest Composition, Api, Mcp, Control and Console, and the conformance tests are the long pole of
CI on Linux and macOS. M1 (BL-2550, plan section 5a) decided on 2026-12-10 that the splits go ahead as planned, with D1
measuring through `Measure-IntegrationThroughput.ps1`.

## Decision

1. **Four new project pairs**, each a `.UnitLibrary` and a `.UnitTests` in the same folder (ADR-0079), held to the quality gates
   (100% line and branch coverage, complexity 10, CRAP 30):

   | Library | Folder | Holds |
   | --- | --- | --- |
   | `Surl.Composition.Stores.UnitLibrary` (+ `.UnitTests`) | `Application/` | the store extension point and every shared store's composition, save, load, snapshot and restore (S1) |
   | `Surl.Cli.Help.UnitLibrary` (+ `.UnitTests`) | `Application/` | `--help`, `--aihelp`, `--manual`, `--version` and the exit-code guidance text (S2) |
   | `Surl.Conformance.UpstreamTestCases.UnitLibrary` (+ `.UnitTests`) | `Conformance/` | the interpreter for upstream curl's test cases and the tracked `UpstreamTestCases/` folder (S3) |
   | `Surl.Conformance.CurlPort.UnitLibrary` (+ `.UnitTests`) | `Conformance/` | the ADR-0083 checks of the Curl port's client (S3) |

   The solution folders are `/Application/` and `/Conformance/`, in ordinal order; the names sort so each `.UnitTests` follows its
   library (`Surl.Cli.Help.*` before `Surl.Cli.UnitLibrary`; `Surl.Composition.Stores.*` before `Surl.Composition.UnitLibrary`;
   `Surl.Conformance.CurlPort.*` and `Surl.Conformance.UpstreamTestCases.*` after `Surl.Conformance.UnitTests`).

2. **Stores (S1) seam and moves.** The seam is ADR-0200's store extension point. It moves: `StoreRegistry`, `StoreDescription`,
   `StoreRegistrationException`, `StoreOrdering`, `BuiltInStoreOrder`, `StoreFolderNames`, `SameNameStores`, `StoreLoadWalk`,
   `DelegateStoreAdapter`, `AdditionalStore`, `LoadedServiceStore`, `ServiceState`, `ServiceStateLoadException`,
   `StoresSavedWhenDisposed`, `TakenSnapshot`, `ComposedSnapshot`; `DataDirectoryLock`, `DataDirectoryLockOutcome`,
   `DataDirectoryProbe`, `ContentFileSystemStoreFolder`; `CoreStoreRegistrations` and the 22 `*StoreRegistration.cs` files
   (including those added since the plan, `ScriptedResponseStoreRegistration` for `routes` (ADR-0201), `XmppAccountStoreRegistration`
   (ADR-0204) and `TelnetScriptStoreRegistration` (ADR-0205)); `ComposedStores.cs` and its 12 partials; the `Composed*` page and
   result types (`ComposedFileContents`, `ComposedFolderEntry`, `ComposedFolderPage`, `ComposedKeyPage`, `ComposedLogPage`,
   `ComposedMailboxInfo`, `ComposedMailMessage`, `ComposedMailMessagePage`, `ComposedMailMessageSummary`, `ComposedQueuePage`,
   `ComposedReadOutcome`, `ComposedReadResult`) and `ComposedStoreException`; `AccountBookStoreOperations`,
   `AccountOperationArguments`, `AccountGroupExpansion`. 72 files today.
   `ComposedStores` moves whole, since a partial class cannot span assemblies.

3. **What stays in Composition.** Server start and serving (`SurlServerComposition`, its `Start` partial, `ComposedServing`),
   the protocol registrations and routing servers, TLS, authentication, SSH, faults and events, `ComposedProtocolServices`,
   `ComposedControlTarget`, and **`CommandLineStoreSeeds`**, which stays so that Stores does not reference `Surl.Cli`.

4. **Stores is a composition root.** It is added to `CompositionRoots` in `ProtocolIsolationTests.cs` (line 60, with its own
   constant beside `Composition`); no protocol server, extended server or horizontal library may reference it, it references no
   host, and `Surl.Composition.UnitLibrary` references it. Stores references `Surl.Protocol.Abstractions`, `Surl.Content`,
   `Surl.Core`, `Surl.Output`, `Surl.Authentication`, `Surl.TlsSrp`, `Surl.MailStore`, `Surl.MessageBus`,
   `Surl.Control.UnitLibrary` (for `IControlSnapshot`) and the protocol libraries that own a store type: `Surl.Protocol.Http`,
   `Surl.Protocol.Ldap`, `Surl.Protocol.Telnet` and the extended Amqp0, AzureStorage, DnsQuery, GoogleCloudStorage, Kafka,
   McpServer, Mqtt5, OciRegistry, Redis, S3 and Xmpp libraries. It never references `Surl.Cli`, a host or `Surl.Composition`.
   The exact list is what the moved files `using` when C2 to C5 land. `Surl.Api`, `Surl.Mcp.UnitLibrary` and
   `Surl.Control.UnitLibrary` change `using` lines only; `Surl.Api`'s public surface stays as it is. Cross-boundary `internal`
   members of the moved types become `public` with XML documentation; `InternalsVisibleTo` (AOT-safe) is for
   `Surl.Composition.Stores.UnitTests` and `Surl.Composition.UnitTests` only.

5. **Cli help (S2).** `Surl.Cli.Help` takes `AiHelpText`, `AiHelpProse` (and its per-topic partials after B1),
   `AiHelpExamples`, `AiHelpExample`, `AiHelpExamplePrecondition`, `AiHelpTopic`, `AiHelpTopics`, `HelpText`, `HelpLayout`,
   `HelpAnswer`, `ManualText` (per-section partials after B2), `ExitCodeGuidance`, `ExitCodeGuidanceTable` and `VersionText`.
   `OptionHelp`, `HelpCategories` and `HelpCategory` stay in `Surl.Cli`, because the option table uses them, and Help references
   `Surl.Cli` one way. **Prerequisite (C7):** `CommandLineOutcome` today names `HelpText`, `AiHelpText`, `ManualText` and
   `VersionText` and is the only non-help Cli file that does. It carries what was asked (the request and its subject), and the
   hosts render it: `CommandLineRunner` in `Surl.Console` and `AiHelpResourceProvider` in `Surl.Mcp.UnitLibrary`. The completeness
   tests keep their names (`AiHelpFactsTests`, `AiHelpTextTests`, `ManualTextTests`, `HelpTextTests`,
   `CommandLineRunnerAiHelpTests`); C8 changes root `CLAUDE.md`'s `--aihelp` convention to name the new project.

6. **Conformance (S3).** `Surl.Conformance.UpstreamTestCases` takes the upstream test-case interpreter and
   `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/` (data, certs, `COPYING`, `SHA256SUMS`,
   `Import-UpstreamTestCases.ps1`, `README.md`), which moves with its tests and keeps the folder name `UpstreamTestCases`.
   `Surl.Conformance.CurlPort` takes the Curl-port checks (the `CurlPortBesideUpstreamCurl*` tests and
   `CurlPortClientRunner`, `CurlPortTestCaseClient`, `PinnedCurlPortClientOnThisMachine`), so ADR-0083's "never an expected value,
   never evidence" is visible at project level and its tests stay `Integration`. The pinned-upstream harness stays in
   `Surl.Conformance.UnitLibrary`; both new libraries reference it. `Conformance/` is already outside the folders
   `EveryProjectOutsideTheHostsAndConformance_ReferencesNoCompositionRoot` scans (`Foundation`, `Cryptography`, `Protocols`),
   so the new projects need no exemption edit.

7. **Order and ownership.** C1 scaffolds all eight projects and is the only task that edits `Surl.slnx`. The Composition chain
   (C2 to C6), the Cli chain (B1, B2, C7, C8) and the Conformance chain (C9, C10) then run side by side, each frozen through
   `Tasks/Freeze.md`; D1 measures the result. C4 and C7/C8 do not run together (both touch `Surl.Mcp.UnitLibrary`), nor do C8 and
   C9 (both edit root `CLAUDE.md`). Every move keeps every byte `surl` sends and prints identical, so nothing is measured
   against upstream curl; the oracles are the byte diffs and tests the plan names. The move uses `git mv`, which keeps blame.

8. **What the plan missed (found by reading the code on 2026-12-10, a chain must handle each):**
   - `MailStoreRegistration.LoadAsync` and `BuildAsync` take `SurlCommandLine`, and `AccountGroupExpansion.Compose` reads
     `Surl.Cli` types. Stores must not reference Cli, so C3 and C4 split each: the part that reads the command line stays in
     Composition (beside `CommandLineStoreSeeds`) and passes Stores plain values.
   - `AdditionalStore` takes `Func<ComposedProtocolServices, ISurlStore>`, and `ComposedProtocolServices` stays in Composition
     (it holds the SSH, HTTP and cookie services). C2 gives Stores a small interface exposing `GetStore<T>()`, implemented by
     `ComposedProtocolServices`, and `AdditionalStore` takes that.
   - `MailOwnerAgreement` (used by `AccountStoreRegistration`, `CoreStoreRegistrations`, `MailStoreRegistration`),
     `IdentifierRandomNumberGenerator` (used by `TlsSrpAccountStoreRegistration`) and `MailboxComposition` (named by a
     `MailStoreRegistration` comment and `DescribeRouteFailure` reference) are in Composition and not in the plan's list.
     `MailOwnerAgreement` and `IdentifierRandomNumberGenerator` move to Stores in C3; `MailboxComposition` reads the command
     line and stays, so its `DescribeRouteFailure` reference is cut.
   - `ComposedSnapshot` implements `IControlSnapshot`, so Stores references `Surl.Control.UnitLibrary` (which references only
     Abstractions and HttpServing, so there is no cycle).
   - `Surl.Control.UnitTests` (`ControlAiHelpRoutesTests`) uses `AiHelpText`; C8 adds the Help reference there as well as to
     Console, Mcp and their tests, not only `Surl.Console` and `Surl.Mcp.UnitLibrary`.
   - S3 also edits files the plan did not name: `.claude/settings.json` (the `Read(./Conformance/.../UpstreamTestCases/data/**)`
     rule), `.gitattributes` (four lines), `.gitignore` (a comment), `.github/workflows/curl-port-phase-7.yml` (two
     `dotnet build` / `dotnet test` pairs filtering `CurlPortBesideUpstreamCurl`), `Conformance/Surl.Conformance.UnitLibrary/CLAUDE.md`,
     `.claude/rules/testing.md`, `.claude/agents/task-planner.md`, `.claude/skills/task-board/SKILL.md` and
     `.claude/skills/task-board/task-board.ps1` (they name `Surl.Conformance.UnitTests`), the `Surl.Console.csproj`
     `InternalsVisibleTo Surl.Conformance.UnitTests` line (the new test projects need the same), and
     `Surl.Conformance.UnitTests.csproj`'s `UpstreamTestCases\...` copy items. `Surl.Conformance.UnitLibrary` holds both
     the upstream clients and the Curl-port clients today, so C9 and C10 first decide which library each file goes to.
   - `AiHelpProse.cs` and `ManualText.cs` are single files today; B1 and B2 split them before C8 moves them.

9. **Rejected options** (plan section 2.2):
   - Composition modules per protocol family: 9 of 87 tasks name a family, the simulation reaches 7.25 against 7.77, and it
     needs a new composer rule.
   - `Surl.Composition.Security`: 3 of 87 tasks.
   - Splitting `Surl.Protocol.Abstractions`: about 60 projects reference it and it is the contract; serialising on it is intended.
   - Splitting `Surl.Api`, `Surl.Mcp`, `Surl.Control` or `Surl.Console`: they are hosts and packages; `Surl.Api` is already
     split per store into files, so naming files in `touches` (N3) is enough.
   - Splitting protocol servers (one family, one library) and `Surl.Authentication` (low collision blame).
   - Doing nothing: M1 showed the lock no longer caps landings, so capacity is what remains.

10. **M1 outcome.** BL-2550 decided on 2026-12-10 that the splits go ahead as planned. D1 (BL-2564) measures with
    `Measure-IntegrationThroughput.ps1` instead of `sim3.ps1` and `blame.ps1`, and records its figures as an amendment to this ADR.

11. **Start conditions (plan section 5) and the state when this ADR was written** (2026-12-10, 13:27 local; nothing below is
    yet true unless it says so):
    1. A2 (BL-2546) and A4 (BL-2548) are Done: **true.**
    2. No task in Doing or Blocked touches `Application/*`, `Conformance/*` or `Surl.slnx`: **true at this writing** (Doing held
       BL-2551 and BL-2567, which names two Xmpp projects); to be checked again by the coordinator before BL-2552.
    3. Master is green on three operating systems at the commit the refactor branches from, and that SHA is recorded here:
       **not yet.** `master` is at 72a9a972c; its `ci.yml` run's Windows, Linux and macOS build-and-test jobs passed, but the run
       is marked failed because the macOS "Upstream test cases" job was cancelled. **The branch-from SHA is therefore not
       recorded.** The coordinator records it in this ADR's Log below, with the run, once a `ci.yml` run on `master` is green in
       every job; BL-2552 does not start before.
    4. A baseline `Measure-CodeQuality` report is clean and saved: **not yet.**
    5. The help, aihelp, manual, version and MCP-resource outputs are saved as the byte oracle: **not yet.**
    6. `git worktree list` shows only the main checkout: **not yet.** It also lists two locked lane worktrees under
       `.claude/worktrees` (this task's and `agent-a0f45fdeac0bcb1c5`).

## Consequences

- A store change touches `Surl.Composition.Stores.*` only, a help change `Surl.Cli.Help.*`, and an upstream-case or Curl-port
  change its own conformance pair; the simulated capacity rises from 6.94 to about 7.8.
- `ProtocolIsolationTests` gains a composition root and a test that Stores references no host and no Cli.
- Eight projects are added by C1, and `Surl.Api`'s package gains `Surl.Composition.Stores.dll` through
  `BuildOutputInPackage @(ReferenceCopyLocalPaths)`; C4 verifies it with `dotnet pack`.
- Until D1 lifts `Tasks/Freeze.md`, other tasks overlapping a frozen path wait.

## Log

- 2026-12-10: Written by BL-2551. The branch-from SHA and the start conditions marked "not yet" are open; see decision 11.
- 2026-12-10: The refactor branches from master at 4166e1e34 (PR #202's merge of factory/phase-1 at 380ff5763). CI passed on Windows, Linux and macOS for 380ff5763: ci.yml run 48639820766 and release.yml run 48639820681 (macOS jobs re-run after runner losses and one time-out, which BL-2568 fixed). git worktree list showed only the main checkout. Recorded by the coordinator.
- 2026-12-10: BL-2562 (C9) moved the interpreter and its tests. Decided by the coordinator pending Stewart: `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/` (data, certs, `COPYING`, `SHA256SUMS`, `Import-UpstreamTestCases.ps1`, `README.md`) did **not** move, because root `CLAUDE.md` and `.claude/settings.json` (`Read(./Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/**)`) name that exact path and changing either is Stewart's. Decision 6's sentence that the folder moves is therefore not yet carried out; whether it moves later is Stewart's call. `Surl.Conformance.UpstreamTestCases.UnitTests` links the folder's files (`None Include` with `Link`, copied to its output as `UpstreamTestCases\...`) and its tests read `AppContext.BaseDirectory\UpstreamTestCases`, unchanged. `.gitattributes`, `.gitignore`, `curl-port-phase-7.yml` (its two filters run Curl-port tests that stay) and the task-board script needed no edit for that reason.
- 2026-12-10: BL-2562 library split, which decision 8's last bullet left to C9. Moved to `Surl.Conformance.UpstreamTestCases.UnitLibrary` (namespace `Surl.Conformance.UpstreamTestCases`): 71 files, every `UpstreamTestCase*` type, the two upstream clients, `UpstreamLibtestAvailability`, the file-system and DNS seams of the interpreter and `UpstreamTestCertificate*`. Left in `Surl.Conformance.UnitLibrary` because a Curl-port type uses them and the library may not reference the new one: `IUpstreamTestCaseClient`, `UpstreamTestCaseClientRun`, `UpstreamTestCaseOutcome`, `UpstreamTestCaseResult` and the three `UpstreamTestCasePort*` types; C10 moves the port types and may then move the other four. `UpstreamCurlLocator.LibtestProgramFileName` now owns the `libtests` name that `UpstreamTestCaseLibtests.ProgramFileName` reads. Tests: 64 files moved. Helpers both projects need (`PinnedUpstreamCurl`, `SshTestKeys`, `ArrivalOrderedReceivedLog`, `Http3GatewayCertificate`, `Libssh2KeyExchangeDefect`, `ClientBytesRelay`, `CurlVersionSamples`) stay in `Surl.Conformance.UnitTests` and are compiled into the new test project by link, internal in each. The Curl-port tests that remain there reference the new test project and use a few of its types, made public for it (`UpstreamTestCasesAgainstSurlTests.CaseRun` and `CaseClient`, `UpstreamTestCaseText`, `UnitTestInMemoryRunFiles`); C10 should take the linking or the reference to its own project. The Curl port stays out of every expected value (ADR-0083).
- 2026-12-10: BL-2563 (C10) moved the Curl-port checks. Decided by Claude under Stewart's delegation. Library: 41 files to `Surl.Conformance.CurlPort.UnitLibrary` (namespace `Surl.Conformance.CurlPort`): every `CurlPort*`, `Libcurl*`, `PinnedCurlPortClient`, `PinnedLibcurlChoice`, `UnpinnedCurlPortClientException`, `RequestBytesNormalisation`, `WebSocketFrameUnmasking` and the three `UpstreamTestCasePort*` types. `IUpstreamTestCaseClient`, `UpstreamTestCaseClientRun`, `UpstreamTestCaseOutcome` and `UpstreamTestCaseResult` stay in `Surl.Conformance.UnitLibrary` because the upstream test-case interpreter uses them and may not reference the Curl-port library; `ClientByteTranscript` stays because the relay the upstream test-case tests link names it. `UpstreamTestCaseClientRun.From(CurlPortClientRunResult)` became `CurlPortClientRunResult.ToUpstreamTestCaseClientRun()` so the harness no longer names a Curl-port type. Tests: 78 files (the `CurlPortBesideUpstreamCurl*` Phase 7 classes, the `PinnedCurlPort*` and `PinnedLibcurl*` tests, their support code and the unit tests of the moved types) moved with `git mv`; the SHA-256 disjointness test moved from `UpstreamCurlBuildPinsTests` to `CurlPortClientPinsTests`. `nameof(UpstreamCurl...Tests)` mirror names became string literals, so no Curl-port test references an upstream-curl test class. The Curl-port test project reaches the upstream test-case tests' `CaseRun`, `CaseClient`, `UpstreamTestCaseText`, `UnitTestInMemoryRunFiles` and the helpers they link through `InternalsVisibleTo`, so C9's `public` on them is back to `internal`; `RunBesideAsync` returns a tuple so the upstream tests do not name a Curl-port row. `Surl.Conformance.UnitTests` no longer references the upstream test-case projects. Helpers both it and the Curl-port tests need (`SurlOnLoopback`, `IsolatedCurlHome`, `AccountsFile` and others) stay there and are compiled into the Curl-port tests by link. `curl-port-phase-7.yml` builds and tests the new project with the same filter, `release.yml` runs it against the published binary, and `Surl.Console` shows its internals to it. The Curl port stays out of every expected value (ADR-0083).
- 2026-12-10: Amendment by BL-2564 (D1), the final check and the measured effect. Decided by Claude under Stewart's delegation. Measured on `factory/phase-1` at 110812eb6 plus this task's docs, with `Measure-IntegrationThroughput.ps1` (decision 10's replacement for `sim3.ps1` and `blame.ps1`).
  - **Quality.** Whole-solution `Measure-CodeQuality.ps1`, not under the lock. Baseline (BL-2551/BL-2552, `Z:\repos\Surl.lanes\split-baseline\coverage-baseline.json`): 84 assemblies, 121278 of 121278 lines, 46293 of 46293 branches, 0 failing members, worst CRAP 10. After: 88 assemblies, 121555 of 121555 lines, 46299 of 46299 branches, 0 failing members, worst CRAP 10, thresholds 100/100/complexity 10/CRAP 30 unchanged, 38 exclusions in both. The four added assemblies are `Surl.Cli.Help.UnitLibrary` (2497 lines, 161 branches, 237 members), `Surl.Composition.Stores.UnitLibrary` (2871, 654, 631), `Surl.Conformance.CurlPort.UnitLibrary` (1134, 442, 214) and `Surl.Conformance.UpstreamTestCases.UnitLibrary` (2376, 1084, 493); no assembly left. Source sizes: `Surl.Composition.UnitLibrary` 6280 to 3427 lines (1251 to 630 members), `Surl.Cli.UnitLibrary` 5555 to 3319 (748 to 648), `Surl.Conformance.UnitLibrary` 4024 to 511 (805 to 98). Line totals rose by 277 and branch totals by 6 across the solution (new seams and tests' support code), all covered.
  - **Landings after the chains started** (`-Since 2026-12-10T13:30 -SplitAt 5d542efbe`, BL-2551's landing): 15 tasks landed from 16:34 to 18:25 (1.8 h), 7.6 an hour over the span, at most 9 in any 60 minutes; busy gap median 8.5 min (p25 4.1, p10 2.3), 7.1 an hour; claim to done median 14.6 min (p25 12.6, p75 22.8). M1's "after Phase A" figures were 3.4 min, 17.7 an hour (4 gaps) and 17.2 min median claim to done. These are **not comparable and must not be read as a slowdown**: the 15 tasks are the C chain (BL-2552 to BL-2563) plus BL-2569, BL-2570 and BL-2571, which depend on one another and ran two or three lanes at a time, so the chain, not the lock or capacity, set the pace.
  - **Lock hold.** Only two integrations since M1 wrote their hold in a task Log or note: BL-2562 52 s and BL-2565 42 s, both on the unmoved path; the other chain tasks did not record it. Two samples say the lock stayed under a minute; they cannot give a median or a p90, and there is still no lock log (plan section 6 item 2).
  - **Capacity simulation.** `-SimulateFrom 2568` (the first task filed after C0 was written: BL-2568, 14:59 local) holds 5 tasks, 2 waves, 2.50 a wave: too few to say anything, and BL-2569 to BL-2571 were filed by the chain itself. The wide sample, `-SimulateFrom 1900` on the current board, gives 673 tasks, 99 waves, 6.80 a wave (M1: 6.94 at d55c218d9, 6.82 at 39914f4db). It cannot rise yet: the simulation reads the `touches` each task was filed with, and 668 of those 673 were filed before the split, naming `Surl.Composition.UnitLibrary` (551 blocked placements), `Surl.Cli.UnitLibrary` (132) and `Conformance` (71) as they were. The paths now are `Application/Surl.Composition.UnitLibrary`, `Application/Surl.Composition.Stores.UnitLibrary`, `Application/Surl.Cli.Help.UnitLibrary`, `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary` and `Conformance/Surl.Conformance.CurlPort.UnitLibrary`; the plan's gain (6.94 to about 8.06, ceiling 8.38) is a prediction for tasks filed with the new paths and is neither confirmed nor refuted. The next audit should run `Measure-IntegrationThroughput.ps1 -SimulateFrom 2573` once about 200 tasks exist after the split.
  - **Freeze.** `Tasks/Freeze.md` holds no frozen path and no allowed task.
- 2026-12-17: Amendment by BL-2573 (D2), the measurement D1 could not take. Measured on `factory/phase-1` at 5b91a76d2 with `Measure-IntegrationThroughput.ps1`; the board held 344 tasks numbered BL-2573 or later (343 Done, plus BL-2573 itself in Doing). Nothing is decided here beyond the verdict; no code changed.
  - **Capacity simulation, the headline.** `-SimulateFrom 2573` gives 344 tasks, 41 waves, **8.39 tasks a wave** (cap 9, a task with no touches overlaps nothing; `-EmptyTouchesOverlapEverything` gives the same 8.39). The plan predicted 8.06 with a ceiling of 8.38. M1 was 6.94 at d55c218d9 and 6.82 at 39914f4db; D1 was 6.80 (`-SimulateFrom 1900`, past tasks with old touches). The same script on the 344 tasks filed just before the split (`-SimulateFrom 2229 -SimulateTo 2572`) gives 62 waves, **5.55**, so same-sized slices of the board read 5.55 before and 8.39 after. Halves of the new sample: BL-2573 to BL-2800 (228 tasks) 8.14, BL-2801 and later (116 tasks) 7.25, because the later tasks cluster on the Http library. `-SimulateFrom 1900` on today's board (1017 tasks, 124 waves) reads 8.20, a mix of old and new touches.
  - **Paths that kept a task out of a wave** (count per task per wave): `Protocols/Http/Surl.Protocol.Http.UnitLibrary` 58, `Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs` 52, `Application/Surl.Api/SurlServerOptions.cs` 44, `Documentation/Planning/Decisions/README.md` 38, `Foundation/Surl.Protocol.Abstractions.UnitLibrary` 27; then `Application/Surl.Composition.UnitLibrary/CLAUDE.md` 25, `Surl.slnx` 20 and `Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs` 20. In the 344 tasks before the split the top paths were `Application/Surl.Composition.UnitLibrary` 507, `Documentation/Planning/Decisions` 79, `Application/Surl.Composition.UnitTests` 66 and `Conformance` 57. The whole-project Composition and Cli blocks are gone; what blocks now is a protocol library that a run of Http tasks touch together, three single files every option or server option edits, and the ADR index. The Composition files still named are two files, not the project.
  - **Landings.** Window 2026-12-09 to 2026-12-17 (`-Since` default): 453 landings in 191.8 h (2.4 an hour over the span, the board was idle for long stretches), at most 18 in any 60 minutes (M1 before 24, D1 9), busy gap median 4.8 min (p25 3.3, p10 2.3), so 12.4 an hour while busy (M1 before 15.1, M1 after 17.7 from 4 gaps, D1 7.1). From 2026-12-11 on: 330 landings, busy gap median 4.7 min, 12.9 an hour.
  - **Claim to done.** Median 23.1 min (p25 13.4, p75 36.5) over 446 tasks; from 2026-12-11 on 24.4 min. M1 was 14.5 before and 17.2 after Phase A, D1 14.6. It is longer, not shorter.
  - **Lock hold. Not measurable the way M1 measured it.** Lanes have not written "lock acquired ..., released ..." in task Logs since 2026-12-10; the script finds one sample (BL-2565, 42 s) in the whole board, and no lock log exists (plan section 6 item 2). The latest measured holds are ADR-0202 Amendment 1's 26 integrations of 2026-12-10/11: median 243 s and p90 720 s over all, 4.5 min and 12 min on the moved path, with up to 9 lanes at once. Those are not from the split's period or sample, so they stand in for lock hold, labelled as such.
  - **Not measurable, and why.** Shift logs and herdr tabs are gone: since 2026-12-03 lanes are Claude Code subagents, so no lane-count history exists. Landing and claim commits are the only record. Claim to done includes time spent waiting in the ticket queue (Amendment 2 of ADR-0202), which is not separated out.
  - **Confounds.** (1) The simulation reads the `touches` each task was filed with. It measures how finely the board is described, not what ran: the split lets task-planner name `Surl.Composition.Stores.UnitLibrary` or `Surl.Cli.Help.UnitLibrary` instead of the whole Composition project, but a different mix of work (the Http cluster, mostly) also moves the number, and it is a greedy count rather than a replay. The 5.55 control is the fairest comparison and it comes from a Composition-heavy stretch, so it is lower than the 6.94 of the older, wider sample. (2) Fewer lanes ran lately, three at most, capacity-limited, and the board was often nearly empty (14 landings from 2026-12-14 to 12-17 against 330 from 12-11), so landings an hour and claim to done say little about the split; supply and the lane cap set the pace. They do not confound the simulation, which does not depend on how many lanes ran. (3) The measurement window also holds ADR-0202's short lock, its queue and the 9-lane batch of 2026-12-11, whose lock waits lengthened claim to done.
  - **Verdict: the split paid on capacity, and capacity is all it was predicted to buy.** Tasks startable at once rose from 6.94 (5.55 on the like-sized control) to 8.39, past the plan's 8.06 and at its 8.38 ceiling, and the five projects that blocked most (Composition 834 and the Decisions folder 553 of 1017 in the wide run, now Composition 25 and 20 as single files) no longer do. It did not raise landings an hour (12.4 against 15.1 before) and claim to done is longer (23.1 min against 14.5 to 17.2), but neither could, with fewer lanes and a thin board, and the plan never credited the splits with them; N1 did. The remaining limits are single hot files (`CommandLineOptions.cs`, `SurlServerOptions.cs`, the ADR index, `Surl.slnx`) and runs of tasks on one protocol library, which splitting projects further does not fix. A later audit that wants a throughput verdict needs a lock log and a busy board with nine ready tasks.
