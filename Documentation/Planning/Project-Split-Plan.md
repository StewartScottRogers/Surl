# Plan: split projects and change how work integrates so more agents work in parallel

Measured 2026-12-10 on factory/phase-1 at d55c218d9. This is a plan: nothing in it is built yet.
The protocol-plan template does not apply: no protocol behaviour changes, so nothing is measured
against upstream curl, and every step keeps every byte Surl sends identical.

**Approved by Stewart on 2026-12-10, with this order:** Phase A (tooling) first; then measure
throughput (task M1); then the splits (Phases B to D), with the M1 numbers in hand. Nothing starts
until Stewart says go: every task sits in `Tasks/Deferred` until then. The measuring scripts named
below (`touches2.ps1`, `sim3.ps1`, `blame.ps1`, `comp.ps1`, `sizes.ps1`) were scratch files and are
not in the repository; M1 and D1 rebuild what they need.

**Go given by Stewart on 2026-12-10:** start once PR #200 merged (it merged as a0d36ba24), and
carry on through M1 and the splits while he is away. M1's measured decision governs whether the
splits run as planned, change or stop. **M1 (BL-2550) decided on 2026-12-10: they go ahead as
planned, with D1 measuring through `Measure-IntegrationThroughput.ps1`; see section 5a.**

## Goal
Raise how many tasks run at once (capacity) and how many land per hour (throughput), with the
fewest new projects. Cheap process changes come first, because the evidence shows they are the
bigger lever.

## 1. Evidence
The scripts behind these numbers are in this scratchpad folder: touches2.ps1, files.ps1, blame.ps1,
modsim.ps1, comp.ps1, sim3.ps1, sizes.ps1, plus gitlog.txt and ci.log.

### 1.1 Throughput is capped by the integrate lock, not by capacity
- Claim to done, last 8 days (76 tasks): median 17 min, p25 10, p75 26.
- Gaps between `BL-x done` commits when busy: median 4.4 min, p25 3.2, p10 2.5. The peak hour
  landed 15 tasks.
- Nine lanes at a 17-minute cycle could deliver about 32 tasks an hour. Landings top out at about
  15 an hour, one every 4 minutes or so. That ceiling is the lock: fetch, rebase, dedupe,
  whole-solution `dotnet build -warnaserror`, the whole fast suite, then push.
- For scale, CI on Windows (run 48577659019): build 3 min 53 s, fast tests 3 min 24 s wall. The
  test project durations add up to 315 s on Windows, 535 s on Linux and 1025 s on macOS.
- **Conclusion:** halving the time the lock is held raises throughput more than any project split.

### 1.2 Capacity: what actually collides
- 2,208 tasks were filed since 2026-10-11. Each names 2.8 touch paths across 2.6 projects on
  average.
- 89% of touch paths name a whole project (4,977); only 628 name a file inside one.
- `Test-Overlap` (task-board.ps1 lines 203-216) already supports file paths: `X` overlaps
  `X/file.cs`, `X.UnitLibrary` does not overlap `X.UnitTests`, and `*` overlaps everything. Finer
  touches need discipline, not a new script.
- Tasks per project over 60 days:
  - Documentation/Planning 517
  - Documentation/Conformance 292
  - Composition.UnitLibrary 251, Composition.UnitTests 229
  - Cli.UnitLibrary 210, Cli.UnitTests 190
  - Conformance.UnitTests 186
  - Protocol.Abstractions library 105 and tests 102
  - Api 91, Mcp.UnitLibrary 91
  - Http server library 71 and tests 74
- Projects most often touched together: Cli and Composition (73), Cli and Console.UnitTests (60),
  Composition.UnitTests and Console.UnitTests (56).
- **Which path causes each collision.** Over the 645 tasks from BL-1900 on, pairs filed within 30
  IDs of each other (roughly a board's worth): 18,885 pairs, of which 1,991 (10.5%) overlap. The
  paths behind those overlaps:

  | Path | Colliding pairs | Share of overlaps |
  | --- | --- | --- |
  | Surl.Composition.UnitLibrary | 545 | 27% |
  | Surl.Composition.UnitTests | 503 | 25% |
  | `Documentation/Planning/Decisions` named as a folder (35 tasks) | 356 | 18% |
  | Cli library | 110 | |
  | Cli tests | 102 | |
  | Amqp1 library | 89 | |
  | `Conformance` named as a folder | 72 | |
  | the ADR-0146 file | 69 | |
  | Requirements.md | 68 | |

- **Composition tasks are about stores, not protocol families.** Of the 87 Composition tasks since
  BL-1900:
  - 78 name no protocol project, and only 9 name exactly one protocol family.
  - Of the 78: 51 are store work (seed, reset, snapshot, save, account, zone, directory), 16 fix
    comments or docs, 3 are TLS or authentication work, and 8 are other.
- **Greedy capacity simulation.** The same 645 tasks in ID order, packed into waves of at most 9
  with no two overlapping. The figure is the mean number of tasks per wave; the hard cap is 9.

  | Variant | Tasks per wave |
  | --- | --- |
  | As today | 6.94 |
  | ADRs named by file, not by folder | 6.94 |
  | Doc and comment tasks name files | 7.01 |
  | Test projects never collide (ceiling of naming test files) | 7.17 |
  | Composition split into one module per protocol family | 7.25 |
  | **Composition split into Stores and core** | **7.77** |
  | Stores split, doc tasks name files, test projects never collide | **8.06** |
  | Ceiling: no Composition contention at all | 8.38 |
  | Cap raised to 16 (for reference) | 10.4 |

### 1.3 Size and shape
These are one copy's figures. `.claude/worktrees/agent-a0e64cf264fc8e256` holds a second copy of
the source, so raw counts were halved.

| Project | .cs files | Lines | Tests | Refs out | Refs in |
| --- | --- | --- | --- | --- | --- |
| Conformance.UnitTests | 241 | 37.9k | 1,182 fast | 6 | |
| Composition.UnitTests | 157 | 23.6k | 1,350 | | |
| Composition.UnitLibrary | 140 | 13.6k | | **48** | Console, Api, Mcp (and so everything) |
| Cli.UnitLibrary | 91 | 10.6k | | | Composition, Api, Console, Mcp.UnitLibrary, Control.UnitTests |
| Cli.UnitTests | | | 2,111 | | |
| Protocol.Abstractions | 154 | 6.9k | | | about 60 |
| Authentication | 136 | 11.6k | | | 6; 46 tasks, low collision blame |

- Other fan-in: Content about 25, Core about 14, HttpServing and HttpMessage about 11 each,
  MessageBus about 10.
- Whole solution: 167 projects, about 340k lines, about 32.5k fast tests.

### 1.4 Hot files: rebase conflicts under the lock
Commits in the last 60 days that touched each file:

| File | Commits |
| --- | --- |
| Decisions/README.md (append-only ADR index) | 222 |
| Cli AiHelpProse.cs (508 lines, 50 topics in one initializer) | 147 |
| Composition CLAUDE.md (450 lines) | 120 |
| AiHelpTextTests.cs | 86 |
| SurlServerComposition.Start.cs (784 lines) | 82 |
| Requirements.md | 78 |
| Upstream-Test-Case-Pass-Rate.md | 75 |
| ManualText.cs (937 lines) and ManualText tests | 75 each |
| HelpTextTests.cs | 63 |
| Abstractions CLAUDE.md | 55 |
| Glossary.md | 54 |
| Mcp CLAUDE.md | 52 |
| Api README.md | 51 |
| ExtendedProtocolServers.cs | 44 |
| AiHelpExamples.cs | 44 |
| Api SurlServer.cs | 36 |

Because tasks claim whole projects, these files rarely block capacity. They cost time as rebase
conflicts, and that conflict resolution happens inside the lock.

### 1.5 Build and test cost
- Slowest test projects on CI (Windows / Linux / macOS, in seconds):

  | Test project | Windows | Linux | macOS |
  | --- | --- | --- | --- |
  | Api tests | 34 | 12 | |
  | Composition tests | 33 | 50 | 66 |
  | Networking tests | 30 | 29 | 88 |
  | Quic tests | 22 | 15 | 30 |
  | WebTransport tests | 21 | 14 | 24 |
  | Ssh tests | 19 | 36 | 36 |
  | Conformance tests in the pinned-curl conformance steps | | 110 and 41 | 246 and 94 |

- Anomaly: Surl.Output.UnitTests runs 104 tests in 98 s on macOS.
- **Measure-CodeQuality.ps1 always runs `dotnet test Surl.slnx`** with coverage (line 149), even
  with `-Library`. Measuring one library pays for the whole suite.
- Composition references Cli, so a Cli edit, even one help sentence, rebuilds and retests
  Composition, Api, Mcp, Control, Console and their tests.
- Surl.Api packs every ProjectReference DLL through `BuildOutputInPackage @(ReferenceCopyLocalPaths)`
  (csproj line 40), so new assemblies enter the package automatically.

## 2. Recommendations, ranked by gain per effort

### 2.1 Changes that are not project splits (first; no freeze needed)

**N1. Short-lock integration ("verify outside, confirm inside")** — highest gain, 2 tasks.
1. Outside the lock, the lane fetches, rebases onto `origin/factory/phase-1`, runs the full
   `dotnet build -warnaserror` and the fast tests, and records the base SHA it verified on.
2. Under the lock, it fetches again:
   - **If origin has not moved:** dedupe, move the task, push. That takes under a minute.
   - **If origin has moved:** rebase. On a conflict, release the lock, resolve it outside and
     start again. After a clean rebase, run an incremental whole-solution
     `dotnet build Surl.slnx -warnaserror` (analyzers stay solution-wide; unchanged projects are
     skipped). Then `dotnet test` only the **affected** test projects: the reverse transitive
     ProjectReference closure of every project changed between the verified base and the new
     head, plus the lane's own.
   - **Full suite anyway:** if any solution-wide file changed (Directory.Build.props,
     Directory.Packages.props, global.json, Surl.slnx, MSTestSettings.cs, CodeMetricsConfig.txt,
     .editorconfig, *.props, *.targets), or Surl.Protocol.Abstractions changed.
3. Safety nets that stay: CI on three operating systems before every merge to master, and the
   coordinator runs the whole fast suite at least every 10 integrations and before each frozen
   merge pull request.
4. Expected effect: the lock is held for about 0.5-2.5 min instead of about 4-5. The ceiling
   rises from about 13-15 to about 30-60 integrations an hour.

**N2. Scope Measure-CodeQuality.ps1 to the library being measured** — high gain, 1 task.
- With `-Library`, run only the test projects in the library's reverse closure. Those are exactly
  the reports the script already merges per library (header lines 42-46), so the figures do not
  change.
- Run the CA1502 probe build only on the named libraries.
- This cuts lane time and memory (the 64 GB budget) for every "measure before ticking" step.

**N3. Touches discipline, plus a freeze switch in task-board.ps1** — medium gain, 1 task.
- Rules in SKILL.md and task-planner.md:
  - Doc and comment tasks name files (128 of the 645 tasks were of this kind).
  - Tasks that change named production files name their `<Class>Tests.cs` files, which the rule
    "one test class per production class" makes predictable, not the whole test project.
  - Never name `Documentation/Planning/Decisions` or `Conformance` as a folder.
- `new` warns on whole hot projects (Surl.Composition.*, Surl.Cli.*,
  Surl.Conformance.UnitTests) and on the Decisions folder.
- New `next-adr` command: returns the next ADR number not used by a file or by any live task's
  touches, so planners name `Documentation/Planning/Decisions/ADR-0NNN-<slug>.md` exactly. The 35
  folder-wide ADR touches exist because the number was unknown when the task was filed.
- New `Tasks/Freeze.md`: frozen paths plus the task IDs allowed through them. `next` and
  `capacity` skip any other task overlapping a frozen path. Section 5 uses it.

**N4. Remove conflicts on the append-only ADR index** — conflict time under the lock, 1 tiny task.
- `.gitattributes`: `Documentation/Planning/Decisions/README.md merge=union`. Rebase honours
  merge attributes.
- Not for Requirements.md or Glossary.md: their edits are in place, so union is unsafe there.

**N5. Split hot files inside their project** — medium gain, 2 tasks; needs a Cli freeze.
- AiHelpProse.cs becomes one partial file per topic (`AiHelpProse.Amqp1.cs` and so on, the same
  pattern as `ComposedStores.Mail.cs`), with one line per topic in the dictionary. AiHelpExamples
  is split the same way.
- ManualText.cs is split per manual section.
- SurlServerComposition.Start.cs and Composition CLAUDE.md are split later, in C6, after the
  Stores move.

### 2.2 Project splits: 4 new library and test pairs (8 projects)

**S1. Composition to Application/Surl.Composition.Stores.UnitLibrary and .UnitTests** — the best
split. Simulated capacity 6.94 to 7.77, or 8.06 together with N3.
- **Seam:** the ADR-0200 store extension point. Store registration keyed by name, the built-in
  registrations, the ComposedStores facade, seeding, save and load, snapshot and restore, the data
  directory lock, and store operations.
- **Moves (about 60 of 140 files):**
  - StoreRegistry, StoreDescription, StoreRegistrationException, StoreOrdering, BuiltInStoreOrder,
    StoreFolderNames, SameNameStores, StoreLoadWalk, DelegateStoreAdapter, AdditionalStore,
    LoadedServiceStore, ServiceState, ServiceStateLoadException, StoresSavedWhenDisposed,
    TakenSnapshot, ComposedSnapshot.
  - DataDirectoryLock, DataDirectoryLockOutcome, DataDirectoryProbe, ContentFileSystemStoreFolder.
  - All *StoreRegistration.cs (about 22) and CoreStoreRegistrations.
  - ComposedStores.cs and its 12 partials.
  - The Composed* page and result types and ComposedStoreException.
  - AccountBookStoreOperations, AccountOperationArguments, AccountGroupExpansion.
- **Stays in Composition:** server start, serving, protocol registrations, routing servers, TLS,
  authentication and SSH composition, faults and events, the control target, and
  CommandLineStoreSeeds. CommandLineStoreSeeds stays so that Stores does not reference Cli.
- **References:** Composition references Stores. Stores references Abstractions, Content, Core,
  MailStore, MessageBus, and the protocol libraries that own store types (Ldap, Extended Redis,
  DnsQuery, Kafka, Amqp0, Mqtt5, Oci, S3, Azure, Gcs, Mcp). That makes it a **composition root**:
  add it to `CompositionRoots` in ProtocolIsolationTests.cs (line 60).
- **Hosts:** Api, Mcp and Control only change `using` lines. Surl.Api's public surface stays the
  same.
- **Visibility:**
  - Cross-boundary members of ComposedStores become public with XML docs.
  - InternalsVisibleTo (AOT-safe) only for Composition.UnitTests.
  - Partials cannot span assemblies, so ComposedStores moves whole.
- **Tests:** the ComposedStores* tests (24 files), the registration tests, and the store-only
  SurlServerCompositionTests partials (SharedStores, Seeds, SeedChecks, AdditionalStores, Shares,
  DnsZones) move. Tests that start a server stay.
- Coverage is credited from both test projects by the script's merge.

**S2. Cli to Application/Surl.Cli.Help.UnitLibrary and .UnitTests** — medium. Mostly rebuild and
retest cost and conflicts; little capacity.
- **Moves:** AiHelpText, AiHelpProse.*, AiHelpExamples.*, AiHelpExample,
  AiHelpExamplePrecondition, AiHelpTopic, AiHelpTopics, HelpText, HelpLayout, HelpAnswer,
  ManualText.*, ExitCodeGuidance, ExitCodeGuidanceTable, VersionText.
- **Stays in Cli:** OptionHelp and HelpCategories, because the option table uses them.
- **Prerequisite (C7):** today CommandLineOutcome renders AiHelpText, HelpText, ManualText and
  VersionText. It must instead carry what was asked, and the hosts render it: CommandLineRunner in
  Surl.Console and AiHelpResourceProvider in Surl.Mcp.UnitLibrary. Only then does Help reference
  Cli one way.
- **Effect:** a help edit rebuilds Help, Console and Mcp only, not Composition, Stores, Api or
  Control. Under N1, the affected test set shrinks from about 10 projects to 4.
- **Completeness tests:** AiHelpFactsTests, AiHelpTextTests, ManualTextTests and HelpTextTests
  keep their names, so root CLAUDE.md's test names stay true. The project named in its `--aihelp`
  convention changes in the same task.

**S3. Conformance tests to two more pairs** — medium. Gains CI wall time on Linux and macOS
(conformance is the long pole there), plus touches and per-library coverage.
- **Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary and .UnitTests:** the interpreter
  for upstream curl's test cases (77 library files mention UpstreamTestCase), 52 test files, and
  the tracked `UpstreamTestCases/` folder (data, certs, SHA256SUMS, Import-UpstreamTestCases.ps1).
  The path is updated in root CLAUDE.md's `data/` note and in the workflows.
- **Conformance/Surl.Conformance.CurlPort.UnitLibrary and .UnitTests:** the ADR-0083 checks of the
  Curl port's client (62 test files). This also makes "never evidence" visible at project level.
- The pinned-upstream harness stays in Surl.Conformance, and both new libraries reference it.
- Check that the Conformance exemption in
  `EveryProjectOutsideTheHostsAndConformance_ReferencesNoCompositionRoot` recognises the new
  names.

**Rejected, with reasons:**
- **Composition modules per protocol family:** 9 of 87 tasks name a family, and the simulation
  reaches 7.25 against S1's 7.77. It would also need a new composer rule.
- **Composition.Security:** 3 of 87 tasks.
- **Protocol.Abstractions:** about 60 projects reference it, and it is the contract. Serialising
  on it is intended (SKILL.md).
- **Api, Mcp, Control, Console:** hosts and packages. Api is already split per store into files,
  so naming files in touches (N3) is enough.
- **Protocol servers:** one family, one library.
- **Authentication:** low collision blame.

## 3. Order of work (19 tasks, one subagent run each)

Abbreviations: Comp = Application/Surl.Composition.UnitLibrary and .UnitTests; Cli =
Application/Surl.Cli.UnitLibrary and .UnitTests; Conf = Conformance/*.

**Phase A: tooling (no freeze)**
- **A1** `Get-AffectedProjects.ps1` at the repository root: the reverse ProjectReference closure of
  the changed paths between two refs, with the solution-wide-file rules (direct).
  - Touches: the script. Depends on nothing. Runs beside A4 and A5.
  - Verify on 5 recorded ranges: an Abstractions change gives everything; a help-only change gives
    Cli, Comp, Api, Mcp, Console, Control and their tests. PowerShell only; Pester is not
    available on Linux CI.
- **A2** Short-lock integration (docs).
  - An ADR amending the integration step of ADR-0029 and ADR-0047 (number from `next-adr`).
  - Root CLAUDE.md "Dark factory - Integration", `.claude/commands/task-run.md`, the verify skill,
    and the coordinator's subagent brief. Keep the mkdir acquire snippet; the lock is released on
    a rebase conflict.
  - Depends on A1. Verify by dry-running both paths on a throwaway branch; the coordinator then
    times the first 10 integrations.
- **A3** Measure-CodeQuality `-Library`: tests only the reverse closure, and probes CA1502 only on
  the named libraries (direct).
  - Depends on A1.
  - Verify: Surl.Cli (covered from 6 test projects) and Surl.Core give identical line, branch,
    complexity and CRAP figures to a full run.
- **A4** Touches rules (SKILL.md, task-planner.md) and task-board.ps1: the `new` warning,
  `next-adr`, and the Tasks/Freeze.md switch in `next` and `capacity` (direct).
  - Verify on a scratch board.
- **A5** `.gitattributes` union merge for Decisions/README.md (direct).
  - Verify: two branches each append an ADR row, and a rebase keeps both rows without a conflict.

**Phase B and C: splits (per-area freeze)**
- **C0** The ADR "Composition stores, Cli help and the conformance runners get their own projects"
  (docs). Decided by Claude under Stewart's delegation.
  - Covers names, seams, reference directions, Stores as a composition root,
    CommandLineStoreSeeds staying in Composition, and CommandLineOutcome carrying requests.
  - Amends ADR-0099 decision 11 and ADR-0124 decision 2's composer wording. ADR-0079 is unchanged
    (no new category), and ADR-0002's table is unchanged (none of the new projects is a horizontal
    library for protocol servers).
  - Depends on A4.
- **C1** Scaffold all 8 projects empty with `new-project`, and add them to Surl.slnx in ordinal
  order. The order stays correct:
  - Surl.Cli.Help.* sorts before Surl.Cli.UnitLibrary.
  - Surl.Composition.Stores.* sorts before Surl.Composition.UnitLibrary.
  - Surl.Conformance.UnitLibrary, then UnitTests, then UpstreamTestCases.*.
  - In the same task: add Stores to `CompositionRoots` and extend the Conformance exemption.
  - **This is the only task that edits Surl.slnx**, so the later moves run in parallel.
  - Depends on C0.
  - Verify: whole build including `VerifyAotCompatibility`; ProtocolIsolationTests; one
    placeholder test per test project; Measure-CodeQuality on the new libraries.
- **Comp chain** (freeze `Application/Surl.Composition.*`):
  - **C2** Move the registry and description types to Stores. Depends on C1.
  - **C3** Move every *StoreRegistration and CoreStoreRegistrations with their tests. Depends on
    C2.
  - **C4** Move the ComposedStores facade, its 12 partials and the Composed* types. Update the
    `using` lines in Api, Mcp.UnitLibrary and Control.UnitLibrary. Depends on C3.
    - Verify the Api public surface is unchanged.
    - Verify that `dotnet pack Application/Surl.Api -p:BundledProjectReferencesPrivateAssets=all`
      contains Surl.Composition.Stores.dll.
  - **C5** Move save, load, snapshot and the data directory lock (ServiceState, StoreLoadWalk,
    TakenSnapshot, ComposedSnapshot, StoresSavedWhenDisposed, DataDirectory*). Depends on C4.
    - Also run the Integration save and load tests locally.
  - **C6** Split SurlServerComposition.Start.cs into partials by concern. Split Composition
    CLAUDE.md into the store notes (to the Stores CLAUDE.md) and the start-up notes. Then an
    align-and-document review. Depends on C5.
  - Each of C2-C6 is verified with: build, Comp and Stores tests, A3 coverage at 100% for both
    libraries, and ProtocolIsolationTests.
  - Risk: internal members crossing the new boundary. Each task first lists them; above about 30,
    split the task (C4 is the likeliest).
- **Cli chain** (freeze `Application/Surl.Cli.*`, `Application/Surl.Console*` and
  `Application/Surl.Mcp.UnitLibrary`):
  - **B1** Split AiHelpProse and AiHelpExamples per topic. Depends on C0.
  - **B2** Split ManualText per section. Depends on B1.
  - **C7** CommandLineOutcome carries what was asked; CommandLineRunner and
    AiHelpResourceProvider render it. Depends on B2 and C1.
  - **C8** Move the help files and tests to Surl.Cli.Help; Console and Mcp.UnitLibrary reference
    it; the root CLAUDE.md `--aihelp` convention names the new project. Depends on C7.
    - Also verify the AOT publish of Surl.Console and that a help-only edit no longer rebuilds
      Composition (A1's output).
  - B1, B2, C7 and C8 are behaviour-neutral. The oracle is a byte diff of `surl --help all`,
    `--aihelp all`, `--manual`, `--version` and the MCP aihelp resource, plus every aihelp
    completeness test named in CLAUDE.md, including
    `RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`.
- **Conf chain** (freeze `Conformance/*`):
  - **C9** Move the upstream test-case runner and the `UpstreamTestCases/` folder; update root
    CLAUDE.md's data note, ci.yml, release.yml and the import script. Depends on C1.
    - Verify: the pass rate equals the last row of Upstream-Test-Case-Pass-Rate.md, compared case
      for case with `upstream-test-cases-passing.*.txt`; dispatch ci.yml once.
  - **C10** Move the Curl-port checks to Surl.Conformance.CurlPort, keeping the ADR-0083
    "never an expected value" rule. Depends on C9.
    - Verify: fast tests, the CurlPort Integration tests locally, ProtocolIsolationTests.
- **D1** The final check (docs plus measurement). Depends on C6, C8 and C10.
  - Full Measure-CodeQuality (100% everywhere, CRAP 30 or under, complexity 10 or under).
  - CI on three operating systems.
  - Rerun sim3.ps1 and blame.ps1 on the next 200 tasks, and record the numbers as an amendment to
    C0's ADR.
  - Add the new project names to the Glossary, and lift Tasks/Freeze.md.

**Parallel lanes during the refactor:**
- A1, A4 and A5 together; then A2 and A3.
- After C1, the Comp, Cli and Conf chains run side by side.
- Two pairs cannot run together: C4 and C7/C8 (both touch Mcp.UnitLibrary), and C8 and C9 (both
  edit root CLAUDE.md).
- Protocol, Foundation and Cryptography work continues throughout.

**Risks that apply to every task:**
- Coverage moving between projects is caught by A3 after each move.
- AOT: nothing reflective is added; project references and InternalsVisibleTo are AOT-neutral, and
  `VerifyAotCompatibility` covers new projects automatically.
- Leftover worktrees break ProtocolIsolationTests, so C1 needs none left.

**Needs Stewart's approval:** nothing.
- No package: MSBuild, PowerShell and the BCL only.
- No CodeMetricsConfig.txt threshold changes.
- No curl download, no force push, no history rewrite. `git mv` keeps blame.
- Decisions are recorded in the ADRs from A2 and C0; tell him afterwards.

## 4. Expected gain

| Measure | Now | After N1-N4 | After all |
| --- | --- | --- | --- |
| Integrations per hour, ceiling | about 13-15 (peak measured 15) | about 30-60 | about 30-60, with smaller affected sets |
| Simulated tasks startable at once, cap 9 | 6.94 | about 7.0-7.25 | **8.06** (ceiling 8.38) |
| Delivered tasks per hour, 9 lanes | about 15, lock-bound | about 25-30 | about 28-32 |

How the 25-32 figure is reached:
- Lane time without lock waits is unmeasured; assume 12-15 min. With 7-8 tasks running at once,
  that gives 28-40 an hour before friction (rebases, CI dispatches).
- Net estimate: **about 2x throughput**, mostly from N1. The splits add about 15% capacity and cut
  rebuild fan-out for help and conformance edits.
- Caveat: capacity only matters with at least 9 ready tasks on the board. Today Backlog holds 4
  and Doing holds 1, so supply from task-planner bounds throughput as well.

## 5. What "stable" means, and the freeze

**Phase A can start when:** `master` and `factory/phase-1` are at the same commit with CI green on
three operating systems, and no frozen merge pull request is open. Phase A touches only scripts and
docs, so normal work continues beside it.

**Phases B, C and D can start when all of these hold:**
1. A2 and A4 are Done.
2. No task in Doing or Blocked touches Application/*, Conformance/* or Surl.slnx.
3. Master is green on three operating systems at the commit the refactor branches from, and that
   SHA is recorded in C0.
4. A baseline Measure-CodeQuality report is clean and saved.
5. The help, aihelp, manual, version and MCP-resource outputs are saved as the byte oracle.
6. `git worktree list` shows only the main checkout. Today it also shows
   `.claude/worktrees/agent-a0e64cf264fc8e256` (locked), five `Surl.recover/*` worktrees and
   `Surl.lanes/auto-board`.

**Freezing:**
- The freeze is per area through Tasks/Freeze.md:
  - `Application/Surl.Composition.*`: C2-C6.
  - `Application/Surl.Cli.*`, `Application/Surl.Console*`, `Application/Surl.Mcp.UnitLibrary`:
    B1, B2, C7, C8.
  - `Conformance/*`: C9, C10.
- `next` and `capacity` refuse every other task overlapping those paths. task-planner keeps filing
  as normal, and those tasks wait.
- The last task of each chain removes its lines, and that area thaws.

## 5a. M1: measured after Phase A (2026-12-10, BL-2550)

Measured on `factory/phase-1` at 39914f4db with the committed
`Measure-IntegrationThroughput.ps1` (repository root):

```
powershell -NoProfile -File Measure-IntegrationThroughput.ps1 -Since 2026-12-02 -SplitAt f06fd8aac -LockSeconds BL-2543=22,BL-2540=188,BL-2566=40,BL-2541=29
powershell -NoProfile -File Measure-IntegrationThroughput.ps1 -BoardRef d55c218d9
```

"Before" is every task that landed from 2026-12-02 up to f06fd8aac (BL-2547 done, the last
integration on the old procedure). "After" is the five tasks that integrated with ADR-0202's
short lock: BL-2565, BL-2543, BL-2540, BL-2566 and BL-2541. A landing is the commit that adds
the task file under `Tasks/Done`; claim to done runs from the commit that adds it under
`Tasks/Doing`. Lock hold times are what each lane reported (BL-2565 in its task Log, the others
through the coordinator); there is no lock log yet (section 6 item 2).

| Measure | Section 4 "Now" | Before, re-measured by the script | After Phase A (short lock) |
| --- | --- | --- | --- |
| Landings in the sample | 76 tasks, 8 days | 282, 2026-12-02 to 12-10 | **5**, 12:29 to 13:01 local, 3 lanes then 2 |
| Busy gap between landings (gaps up to 30 min), median | 4.4 min | 4.0 min (p25 2.7, p10 2.2) | 3.4 min (4 gaps) |
| Integrations per hour while busy (60 / median gap) | about 13-15 | 15.1 | 17.7 (from 4 gaps) |
| Most landings in any 60 minutes | 15 (peak hour) | 24 (sliding window) | 5 (the whole sample) |
| Lock hold time | about 4-5 min, inferred | not logged; inferred as above | **median 40 s, p90 188 s** (22, 29, 40, 42, 188) |
| Lock-bound ceiling (3600 / median hold) | about 13-15 an hour | about 13-15 | about 90 an hour (19 at the p90 hold) |
| Claim to done, median | 17 min (p25 10, p75 26) | 14.5 min (p25 7.2, p75 30.5) | 17.2 min (p25 15.4, p75 23.9) |
| Simulated tasks per wave, cap 9, BL-1900 on | 6.94 (645 tasks, 93 waves) | 6.94 reproduced at d55c218d9; 6.82 at 39914f4db (668 tasks, 98 waves) | unchanged: Phase A changes no touches of filed tasks |

What the sample can and cannot say:
- **Five samples is not a measurement of throughput.** Only three tasks were ready when the
  short lock arrived, then one more was filed, so the after-sample ran with two or three lanes
  and the board, not the lock, set its pace. The 17.7 an hour comes from four gaps and must not
  be read as a new ceiling; the plan's 30-60 is neither confirmed nor refuted.
- **The lock hold time is measured, and it fell by about 6x.** Four of five integrations took the
  unmoved path and held the lock 22-42 s; the one that had to rebase (BL-2540, origin moved
  twice, 7 then 5 affected test projects) held it 188 s. Even the p90 is under the old typical
  hold. The lock is no longer what caps landings.
- Claim to done did not fall (17.2 min against 14.5-17): the whole build and fast suite still
  run, only outside the lock now, and none of these lanes waited long for the lock. The gain of
  N1 shows up as more lanes landing in parallel, which this sample was too small to exercise.
- The section 1.2 figure of 6.94 counts a task with no touches as overlapping nothing (7 such
  tasks). Under task-board.ps1's own rule, where no touches means `*`, the same sample gives
  6.52 (`-EmptyTouchesOverlapEverything`). The comparison between variants is unaffected.
- On the current board, `Application/Surl.Composition.UnitLibrary` keeps a task out of a wave
  551 times, more than any other path, ahead of the Decisions folder (502) and the Cli library
  (128). The ADR-folder collisions fall away as N3's `next-adr` rule is followed; Composition's
  do not without S1.

**Decision (2026-12-10, BL-2550; decided by Claude under Stewart's delegation): the splits go
ahead as planned, Phases B to D in the order of section 3, with one change to D1.**
- With the lock held for well under a minute, throughput is now bounded by how many tasks can
  run at once and by how many are ready. Capacity is exactly what the splits buy: S1 takes the
  simulation from 6.94 to 7.77 (8.06 with N3), and Composition is still the path that blocks
  most. N1 made capacity the next constraint, so the splits matter more after Phase A, not
  less.
- The smaller rebuild fan-out (S2 and S3) now pays outside the lock rather than inside it: every
  lane's own build and fast-suite run, the affected sets in the moved path (BL-2540's 7 projects
  for one Composition change), and CI wall time on Linux and macOS for conformance. B1 and B2
  also remove the hot-file rebase conflicts in AiHelpProse.cs and ManualText.cs, which are what
  send a lane out of the lock and back to the start.
- Nothing measured argues for dropping a chain: no split was justified by the lock alone (section
  1.1 credited the lock to N1, not to the splits).
- Caveat kept from section 4: capacity pays only while at least 9 tasks are ready. At the time of
  this note Backlog is empty and Doing holds three tasks (BL-2542, BL-2550, BL-2567), so task-planner supply bounds
  throughput as much as either the lock or capacity.
- **Change to D1 (BL-2564):** wherever it says to rerun `sim3.ps1` and `blame.ps1`, it runs
  `Measure-IntegrationThroughput.ps1` instead (`-SimulateFrom` set to the first task filed after
  C0, its "kept a task out of a wave" list in place of blame.ps1), and it records the landing,
  claim-to-done and lock figures beside this table, with the lock log of section 6 item 2 if that
  exists by then. BL-2551 to BL-2563 are unchanged. The coordinator rewrites BL-2564's text when
  it is claimed.

### 5a-D1. Measured after the splits (2026-12-10, BL-2564)

Full figures and their limits are in the amendment to ADR-0206's Log. Beside the table above:

| Measure | M1, after Phase A | After the splits (D1) |
| --- | --- | --- |
| Landings in the sample | 5 (12:29 to 13:01) | 15 (16:34 to 18:25, the C chain, BL-2569 to BL-2571) |
| Busy gap median, per hour | 3.4 min, 17.7 (4 gaps) | 8.5 min, 7.1 (14 gaps); chain-bound, not comparable |
| Most landings in 60 minutes | 5 | 9 |
| Claim to done, median (p25, p75) | 17.2 min (15.4, 23.9) | 14.6 min (12.6, 22.8) |
| Lock hold | median 40 s, p90 188 s (5 samples) | 52 s and 42 s (2 recorded samples; no median or p90) |
| Simulated tasks per wave, cap 9, BL-1900 on | 6.82 at 39914f4db | 6.80 (673 tasks, 99 waves); past tasks keep their old touches, so no gain is visible yet |
| Simulated tasks per wave from BL-2568 | n/a | 2.50 (5 tasks, 2 waves): too small to read |
| Coverage gate | 84 assemblies at 100%/100% | 88 assemblies at 100%/100%, worst CRAP 10, 0 failing |

The 8.06 prediction was untested at D1. BL-2573 (D2, 2026-12-17) measured it on 344 tasks filed with the new paths: 8.39 tasks a wave against 5.55 for the 344 tasks before (ADR-0206 Log, amendment by BL-2573). Landings an hour and claim to done did not improve, with fewer lanes and a thin board; lock hold could not be measured, as no lock log exists.

## 5b. C0 decided (2026-12-10, BL-2551)

[ADR-0206](Decisions/ADR-0206-composition-stores-cli-help-and-the-conformance-runners-get-their-own-projects.md) records
the four project pairs, the seams and the reference directions. Reading the code on 2026-12-10 found what this plan did not
list, and the ADR (decision 8) makes the chains handle it: `MailStoreRegistration.LoadAsync` and `AccountGroupExpansion`
read `Surl.Cli` types (split so Stores never references Cli), `AdditionalStore` names `ComposedProtocolServices`,
`MailOwnerAgreement`, `IdentifierRandomNumberGenerator` and `MailboxComposition` sit outside the plan's list, Stores needs
`Surl.Control.UnitLibrary`, `Surl.Control.UnitTests` uses `AiHelpText`, and S3 edits `.claude/settings.json`,
`.gitattributes`, `.gitignore`, `curl-port-phase-7.yml` and two skill files. Start condition 3 (master green in every `ci.yml`
job, SHA recorded) and conditions 4 to 6 were not yet true when the ADR was written; the ADR's decision 11 has the state.

## 6. Follow-up tasks (for task-planner)

1. **Find why Surl.Output.UnitTests takes 98 s on macOS for 104 tests.**
   - Goal: bring its macOS fast-test time in line with Windows and Linux.
   - Context: CI run 48577659019; it is the second-longest macOS project after conformance.
   - Acceptance: the cause is in Notes; under 15 s on a ci.yml macOS run, or a named reason why
     not.
2. **Log the lock hold time of each integration.**
   - Goal: each integration appends start, end, task ID and the path taken (unchanged or
     affected) to `<main checkout>.lanes\integrate-times.log`.
   - Context: this plan inferred lock time from gaps between done commits; A2's gain needs a
     direct measurement.
   - Acceptance: task-run.md and the brief write the line; a 10-integration sample gives median
     and p90.
3. **`task-board.ps1 simulate -From BL-<n>`.**
   - Goal: prints waves, mean tasks per wave, and the paths behind each collision, as sim3.ps1 and
     blame.ps1 did here.
   - Context: D1 and later audits need a repeatable measurement.
   - Acceptance: on BL-1900 onwards, before the refactor, it prints 93 waves and 6.94.
