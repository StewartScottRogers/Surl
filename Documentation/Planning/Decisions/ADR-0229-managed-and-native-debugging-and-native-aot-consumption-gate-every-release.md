# ADR-0229 - Managed and native debugging and Native AOT consumption gate every release

- **Status:** Accepted
- **Date:** 2026-12-17
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-17, in BL-2919, from Stewart's
  requirement of 2026-12-17 (AOT compatibility, preserved source debugging, native symbols, a Native AOT consumer of the
  generated package, two separate debugging validations and a release gate).
- **Builds on:** [ADR-0098](ADR-0098-surl-api-and-surl-mcp-join-surl-as-products.md) (the three hosts and their
  packages), [ADR-0079](ADR-0079-projects-are-grouped-in-category-folders.md) (layout), [ADR-0191](ADR-0191-the-surl-command-line-is-published-to-nuget-org-as-the-net-tool-surly-surl-console.md)
  (the tool packages pack with `PublishAot` off), [ADR-0103](ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md) decision 7 (the same for
  `surl-mcp`).
- **Oracle:** none. This decides build, packaging and release checks and adds no protocol behaviour, so no upstream curl run is
  involved. The Curl port is not used as evidence or as a test client anywhere in it.
- **Task:** BL-2919. Builds the work of BL-2920 to BL-2937.

## Context

Every Surl production project is AOT compatible already (`IsAotCompatible=true` in `Directory.Build.props`, with the
`VerifyAotCompatibility` target failing the build on an override), and `Surl.Console` and `Surl.Mcp` publish native
(`PublishAot=true` except while packing). Three packages are released: `Surly.Surl.Api` (a library with every referenced Surl
assembly bundled into `lib/net10.0`), `Surly.Surl.Console` and `Surly.Surl.Mcp` (framework-dependent .NET tools). Six runtime
identifiers publish native binaries (win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64).

Nothing in the repository mentions `.snupkg`, Source Link, `ContinuousIntegrationBuild`, `IncludeSymbols` or `SymbolPackageFormat`.
`release.yml` pushes only `.nupkg` files, its `Package` steps archive only the executable (the publish directory also holds
`surl.pdb`, `surl.dbg` or `surl.dSYM`, which `Test-PublishedSurl.ps1` merely allows), and no job consumes `Surly.Surl.Api` from
native code. A consumer therefore cannot step into Surl source, cannot symbolise a native crash of a released binary, and nothing
shows that the package still publishes clean under Native AOT.

## Facts verified (2026-12-17)

- **Pinned SDK.** `global.json` pins `10.0.401` with `rollForward: latestFeature`; `dotnet --version` in the repository prints
  `10.0.405`, the installed 10.0.x feature band that satisfies the pin (10.0.401 itself is not installed on this machine). The
  facts below were checked on 10.0.405 with `global.json` in force.
- **Source Link for GitHub is in the SDK; no package is needed.** The dotnet/sourcelink README (https://github.com/dotnet/sourcelink)
  states: "Starting with .NET 8, Source Link for [GitHub, Azure Repos, GitLab and Bitbucket] is included in the .NET SDK and enabled
  by default" and that such a project "does not need to reference any Source Link packages". Microsoft's library guidance
  (https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/sourcelink) describes the same properties. Read through the
  Context7 documentation index for `dotnet/sourcelink`. On disk, `C:\Program Files\dotnet\sdk\10.0.405\Sdks\Microsoft.SourceLink.GitHub\`
  and `...\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Sdk.SourceLink.targets` ship in the SDK.
- **Confirmed by packing.** A scratch project outside the repository (a one-class library, git origin
  `https://github.com/StewartScottRogers/Surl.git`, `global.json` copied from the repository, SDK 10.0.405) with only
  `PublishRepositoryUrl`, `EmbedUntrackedSources`, `IncludeSymbols`, `SymbolPackageFormat=snupkg` and `ContinuousIntegrationBuild`
  set, and no package reference, produced a `.nupkg` and a `.snupkg`; the `.snupkg` held `lib/net10.0/<name>.pdb` whose Source
  Link document was `{"documents":{"/_/*":"https://raw.githubusercontent.com/StewartScottRogers/Surl/<commit>/*"}}`, and the nuspec
  `<repository>` named the commit. So decision 1 needs no package and Stewart's package rule is untouched; no question for Stewart
  arises from it.
- **Native symbol properties.** The ILCompiler targets of 10.0.16 (`microsoft.dotnet.ilcompiler/10.0.16/build/Microsoft.NETCore.Native.targets`)
  default `StripSymbols` to `true` off Windows and set `NativeDebugSymbols` to `true` when `DebugType` is neither empty nor `none`;
  symbols go to `.dbg` on Linux (`NativeSymbolExt`) and a `.dSYM` through `dsymutil` on macOS. The exact switches are settled by
  BL-2927; this ADR relies only on those two names existing.
- **Not verified here, left to the tasks named:** the trim and AOT warning switches at publish (BL-2926), whether `dotnet nuget push
  X.nupkg` also pushes the `X.snupkg` beside it (BL-2934, from https://learn.microsoft.com/en-us/nuget/create-packages/symbol-packages-snupkg),
  and which debuggers each runner image carries (BL-2933).

## Decisions

1. **Shared MSBuild properties for managed debugging, in `Directory.Build.props` only (BL-2920).** `Deterministic=true` everywhere;
   `ContinuousIntegrationBuild=true` only when `$(GITHUB_ACTIONS)` is `true` (a local build keeps real paths so a local debugger finds
   its files); for non-test projects `DebugType=portable`, `DebugSymbols=true`, `PublishRepositoryUrl=true` and
   `EmbedUntrackedSources=true`; for packable projects only `IncludeSymbols=true` and `SymbolPackageFormat=snupkg`. `PublishAot` is
   never set in `Directory.Build.props` or on a library. *Why:* a deterministic build makes a PDB identify its DLL byte for byte;
   `ContinuousIntegrationBuild` rewrites paths to `/_/`, which Source Link maps back to the commit, and doing it locally would break
   local stepping; `snupkg` is the one symbol format nuget.org accepts; a library with `PublishAot` would publish native code nobody
   references. The bundled assemblies of `Surl.Api` get their PDBs into its `.snupkg` (BL-2921) and the tool packages theirs
   (BL-2922), so a consumer steps into any Surl file, not only `Surl.Api`'s own.
2. **The consumer lives at `Application/Surl.Api.AotConsumer/`, outside `Surl.slnx`, and consumes only the package (BL-2931).** It has
   its own empty `Directory.Build.props` and `Directory.Packages.props` (so nothing from the repository root applies), a
   `nuget.config` that clears the sources and names one local feed folder `packages-local` (gitignored, filled by CI from the `pack`
   job), and a `PackageReference` to `Surly.Surl.Api` at `$(SurlApiVersion)` with no default. *Why:* a project reference would build
   from source with the repository's own properties and prove nothing about the package a consumer gets, its bundled layout or its
   trimming; the empty props files make the consumer see only what NuGet delivers. It is a validation program, not a library, so it
   is exempt from the one-`.UnitTests`-twin rule, from the documentation requirement and from the coverage gate. The repository scans
   that walk `Application/` (BL-2925's) must exclude it by name.
3. **Which checks run by machine in CI and which stay manual.** By machine: portable-PDB id against the DLL's CodeView entry
   (`Test-NuGetSymbolPackages.ps1`, BL-2923); Source Link JSON with GitHub URLs at the tagged commit, nuspec commit, no unmapped
   document and, in the `release` job only, one fetched file whose hash matches the PDB (`Test-SourceLinkInPackages.ps1`, BL-2924);
   `.snupkg` contents; `IsAotCompatible` and `PublishAot` policy and the banned reflection and code-generation APIs (`AotPolicyTests`
   in `Surl.Protocol.Abstractions.UnitTests`, BL-2925); trim and AOT warnings as errors on every native publish (BL-2926); consumer
   publish with warnings as errors, the consumer running and printing `AotConsumer ok`, no managed DLL beside it, native symbols
   present (`Test-AotConsumer.ps1`, BL-2932); native symbol identity and disassembly availability (`Test-NativeSymbols.ps1`, BL-2928
   Windows: PE CodeView GUID and age against the MSF `.pdb`, `dumpbin /disasm`; BL-2929 Linux: ELF build id against the `.dbg` and
   `.gnu_debuglink`, `objdump -d`; macOS: Mach-O UUID against the `.dSYM`, `otool -tv`); and a batch debugger session where gdb, lldb
   or cdb is on the runner (`Test-NativeDebugSession.ps1`, BL-2933, exit 0 pass, 1 fail, 2 skipped, a skip never counted as a pass).
   Stepping, breakpoints and source windows in Visual Studio, VS Code, WinDbg, gdb or lldb are a manual walk-through, one per
   platform, recorded in a task assigned to Stewart (BL-2937). *Why:* ids, JSON, hashes and warnings are exact and cheap to check
   every release; an interactive session is not, and claiming it is automated would be false. **Test A (managed: `.snupkg` and
   Source Link) and Test B (native: `.pdb`, `.dbg`, `.dSYM`) are separate and neither substitutes for the other**: a portable PDB
   has nothing for native frames, and a native symbol file knows nothing of the managed packages.
4. **Native symbols are released.** Each native `surl` and `surl-mcp` archive gets a matching symbol archive for the same runtime
   identifier, `surl-symbols-<rid>` and `surl-mcp-symbols-<rid>` (`.zip` on Windows, `.tar.gz` elsewhere, a `.dSYM` kept whole),
   holding a `SYMBOLS.txt` naming the build id or GUID, the version and the commit, listed in `SHA256SUMS` and attached to the GitHub
   release (BL-2930, 12 more files). Symbols are never stripped without that separate artifact; BL-2927 states `DebugType`,
   `DebugSymbols` and `StripSymbols` explicitly instead of relying on SDK defaults. *Why:* a stripped binary with no symbols cannot
   be debugged after release and the symbols cannot be rebuilt byte for byte later; the checksum list makes a missing archive fail
   the `release` job.
5. **One release gate.** The `release` job of `.github/workflows/release.yml` `needs` every job that runs these checks: the existing
   `publish`, `fast-tests`, `conformance`, `pass-rate` and `pack` and the new `aot-consumer` (BL-2935, one leg per runtime
   identifier, `fail-fast: false`). `pack` runs `Test-NuGetSymbolPackages.ps1` and `Test-SourceLinkInPackages.ps1` (BL-2934),
   `publish` runs `Test-NativeSymbols.ps1` per binary (BL-2930), `aot-consumer` runs `Test-AotConsumer.ps1`. One failure blocks both
   the GitHub release and the nuget.org push. `.snupkg` files are attached beside the `.nupkg` files and pushed to nuget.org
   (BL-2934). *Why:* a check that does not block the release is a report nobody reads.
6. **Native AOT limitations are documented** in `Documentation/Wiki/Native-AOT-And-Debugging.md` (BL-2936): reflection-based
   serialization needs a source-generated context; no `Assembly.Load` plug-ins and no `Reflection.Emit`; symbol formats differ per
   platform; a portable PDB covers managed code only; an optimized native build shows inlined code; stripped symbols need their
   separate artifact; `Surly.Surl.Api` is a managed package and is published native by its consumer, never by Surl.

## Files the later tasks create or change (the contract between them)

| Task | Path |
| --- | --- |
| BL-2920 | `Directory.Build.props` |
| BL-2921 | `Application/Surl.Api/Surl.Api.csproj` |
| BL-2922 | `Application/Surl.Console/Surl.Console.csproj`, `Application/Surl.Mcp/Surl.Mcp.csproj` |
| BL-2923 | `Test-NuGetSymbolPackages.ps1` |
| BL-2924 | `Test-SourceLinkInPackages.ps1` |
| BL-2925 | `Foundation/Surl.Protocol.Abstractions.UnitTests/AotPolicyTests.cs` |
| BL-2926, BL-2927 | `Application/Surl.Console/Surl.Console.csproj`, `Application/Surl.Mcp/Surl.Mcp.csproj` |
| BL-2928, BL-2929 | `Test-NativeSymbols.ps1` |
| BL-2930 | `.github/workflows/release.yml` (`publish` job), `DOWNLOAD.md` |
| BL-2931 | `Application/Surl.Api.AotConsumer/` (`Program.cs`, project file, `Directory.Build.props`, `Directory.Packages.props`, `nuget.config`) |
| BL-2932 | `Test-AotConsumer.ps1` |
| BL-2933 | `Test-NativeDebugSession.ps1`, `Test-AotConsumer.ps1` |
| BL-2934 | `.github/workflows/release.yml` (`pack` and `release` jobs), `DOWNLOAD.md` |
| BL-2935 | `.github/workflows/release.yml` (`aot-consumer` job and the `release` job's `needs`) |
| BL-2936 | `Documentation/Wiki/Native-AOT-And-Debugging.md`, `Documentation/Wiki/Home.md`, `Application/Surl.Api/README.md`, `Documentation/Product/Requirements.md` |
| BL-2937 | `Documentation/Wiki/Native-AOT-And-Debugging.md` (Stewart's manual walk-through) |

If a task on the board names a different path, the board wins and this ADR is amended in the same change.

## Questions for Stewart

None. Source Link is in the SDK, so no package is added. If a later task finds a package would be needed (for example a symbol
tool the SDK lacks), it stops and files a task assigned to Stewart rather than adding one.

## Consequences

- Requirement NFR-021 (`Documentation/Product/Requirements.md`) states the measurable rule: 0 AOT or trim warnings and 0 mismatched
  symbol ids at release. It is Enforced (BL-2936; Amendment 1).
- `Application/Surl.Api.AotConsumer/` is the one `PublishAot` project outside `Surl.Console` and `Surl.Mcp`; the repository scans
  carry that exemption by name, not by a loose skip.
- The `Package` steps of `release.yml` and `DOWNLOAD.md` gain 12 symbol archives and 3 `.snupkg` files; the installers pick
  `surl-<rid>.<ext>` by exact name, which BL-2930 confirms before it adds the files.
- Linux and macOS native checks cannot run on Stewart's Windows machine; they are proved by the `release.yml` legs, so BL-2929 and
  BL-2930 go through a dry run of `release.yml` on `factory/phase-1`.

## Amendment 1 (2026-12-17, BL-2936): what the code does after BL-2933 and BL-2934

Decided by Claude under Stewart's delegation. Two statements above are no longer true of the repository and are corrected here;
nothing is decided differently.

- Decision 2 says the consumer's `nuget.config` clears the sources and names one local feed. Since BL-2933 it clears the defaults and lists
  `packages-local` and nuget.org, with source mapping: `Surly.*` comes only from `packages-local`, everything else (the ILCompiler and runtime
  packs a clean runner must restore) from nuget.org. The consumer still proves the packed package, because no other source can supply `Surly.Surl.Api`.
- Decision 5 says one failure blocks both the GitHub release and the nuget.org push. That holds for `publish`, `pack` and `aot-consumer`, which the
  `release` job `needs`. The `-FetchOne` Source Link check runs inside the `release` job after the GitHub release exists, so a failure there stops the
  nuget.org push but leaves the GitHub release as it is.
- NFR-021 is `Enforced by` its scripts and jobs, with the three release-job steps no workflow has yet run listed as not yet proved (guide:
  `Documentation/Wiki/Native-AOT-And-Debugging.md`).
- Decision 2 says the consumer has its own empty `Directory.Build.props` and `Directory.Packages.props`. It also has an empty
  `Directory.Build.targets`, so no repository-root targets apply either.
- The Consequences once said NFR-021 is `Draft`; it is Enforced.
