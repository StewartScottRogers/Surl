# Native AOT, managed debugging and native debugging

How to build, publish, package, debug and validate Surl for Native AOT: what CI checks by machine,
what stays by hand, and what Native AOT cannot do. The decision is
[ADR-0229](../Planning/Decisions/ADR-0229-managed-and-native-debugging-and-native-aot-consumption-gate-every-release.md);
the measurable rule is NFR-021 in [Requirements](../Product/Requirements.md). Every statement here is
about the repository as it is on 2026-12-17; what is not yet proved says so in "Not yet proved".

## The policy in four lines

1. Every production library is AOT-compatible (`IsAotCompatible=true` in `Directory.Build.props`, and its
   `VerifyAotCompatibility` target fails the build on an override). No library sets `PublishAot`.
2. Only `surl` (`Application/Surl.Console`), `surl-mcp` (`Application/Surl.Mcp`) and the AOT consumer
   (`Application/Surl.Api.AotConsumer`) publish native. `Surl.Console` and `Surl.Mcp` turn `PublishAot` off
   while packing (`_IsPacking`), so their NuGet tool packages are framework-dependent.
3. `Surly.Surl.Api` is a managed package. A Native AOT app that uses it publishes native itself; Surl never does it for the app.
4. A native binary is never stripped without its separate symbol file, and a managed package never ships without its `.snupkg`.

`AotPolicyTests` (`Foundation/Surl.Protocol.Abstractions.UnitTests/AotPolicyTests.cs`) holds lines 1 to 2
in the fast suite: `PublishAot` appears only in the two hosts' project files, `IsAotCompatible` is never set to anything but `true`,
`Directory.Build.props` names no `PublishAot`, and the production source (outside test projects and the consumer) uses no runtime code generation
(`DynamicMethod`, `System.Reflection.Emit`), no dynamic assembly loading (`Assembly.Load`, `LoadFrom`, `LoadFile`), no runtime-built types
(`MakeGenericType`, `Type.GetType(name)`, `Activator.CreateInstance(type)`), no trim or AOT warning suppression and no `JsonSerializer` call
without source-generated metadata, and puts no `RequiresUnreferencedCode`-style attribute on a public member. Its `KnownHits` list is empty.

## Test A and Test B are separate

| | Test A, managed | Test B, native |
| --- | --- | --- |
| What you debug | The `Surly.Surl.Api`, `Surly.Surl.Mcp` and `Surly.Surl.Console` packages: .NET assemblies | The native `surl`, `surl-mcp` and AOT consumer binaries |
| What gives you source | `.snupkg` portable PDBs with Source Link | The native symbol file (`.pdb`, `.dbg` or `.dSYM`) |
| Needs | Visual Studio or VS Code with the C# extension | WinDbg, Visual Studio, gdb or lldb |

Neither substitutes for the other. A portable PDB has nothing for native frames, and a native symbol file knows nothing of the managed
packages. A pass of one is never reported as a pass of the other.

## Build, publish and pack

| What | Command |
| --- | --- |
| Whole solution, as CI builds it | `dotnet build Surl.slnx -warnaserror` |
| Native `surl` | `dotnet publish Application/Surl.Console -c Release -r win-x64 -o publish` (any of `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`; Native AOT does not cross-compile between operating systems, so run it on that operating system) |
| Native `surl-mcp` | `dotnet publish Application/Surl.Mcp -c Release -r win-x64 -o publish-mcp` |
| `Surly.Surl.Api` package | `dotnet pack Application/Surl.Api -c Release -p:Version=0.0.0-test -p:BundledProjectReferencesPrivateAssets=all -o nupkg` |
| `Surly.Surl.Mcp` package | `dotnet pack Application/Surl.Mcp -c Release -p:Version=0.0.0-test -o nupkg` |
| `Surly.Surl.Console` package | `dotnet pack Application/Surl.Console -c Release -p:Version=0.0.0-test -p:PublishDocumentationFile=false -p:PublishReferencesDocumentationFiles=false -o nupkg` |

The pack commands are the `pack` job's steps in `.github/workflows/release.yml`. `release.yml`'s native publish adds
`-p:Version=...`, the two documentation switches and `-p:AllowedReferenceRelatedFileExtensions=.none`, so the publish directory holds
the executable and its native symbol file only.

Every non-test project builds deterministic, with a portable PDB, `PublishRepositoryUrl` and `EmbedUntrackedSources`, and every pack makes a
`.snupkg` beside the `.nupkg` (`Directory.Build.props`). `ContinuousIntegrationBuild` is on only when `GITHUB_ACTIONS` is `true`, so a local
build keeps real paths and a local debugger finds its files. Source Link for GitHub is in the .NET SDK; no package is referenced for it.
`Surly.Surl.Api` bundles every Surl assembly it needs into `lib/net10.0`, and its `.snupkg` holds the PDB of each one
(`BundleReferencedProjectSymbols` in `Application/Surl.Api/Surl.Api.csproj`), so a consumer can step into any Surl file, not only `Surl.Api`'s own.

Both native hosts also state their trim and AOT behaviour in their project files: `ILLinkTreatWarningsAsErrors` and `IlcTreatWarningsAsErrors`
are `true`, `TrimmerSingleWarn` is `false`, and a Release publish sets `DebugType=portable`, `DebugSymbols=true`, `NativeDebugSymbols=true` and
`StripSymbols=true`. A native publish with any IL trim or AOT warning fails.

## Test A, managed: `.snupkg` and Source Link

What a package consumer gets: the `.snupkg` of each package, on nuget.org's symbol server
(`https://symbols.nuget.org/download/symbols`) once a release has pushed it, and attached to the GitHub release beside the `.nupkg`
(`DOWNLOAD.md`, the paragraph on `.snupkg` files). Each PDB records, through Source Link, `https://raw.githubusercontent.com/StewartScottRogers/Surl/<commit>/*`
for the commit the release was built from, so the debugger downloads the exact source file.

Setting up a debugger (last checked with Visual Studio 2026 driven by a script; see "Last manual debugging walk-through"):

1. Visual Studio, Tools > Options > Debugging: turn on "Enable Source Link support", add the NuGet.org Symbol Server under Symbols, and turn off "Enable Just My Code".
2. Add a `PackageReference` to `Surly.Surl.Api`, set a breakpoint on the line that calls `SurlServer.StartAsync`, run, and step into it (F11).
   The debugger loads `Surl.Api.pdb`, downloads the source file for the release's commit and shows it. Stepping further goes into the bundled
   assemblies (for example `Surl.Core.UnitLibrary`).
3. VS Code with the C# extension does the same with its own symbol and Source Link settings.

Checked by machine:

| Script | Checks | Local command |
| --- | --- | --- |
| `Test-NuGetSymbolPackages.ps1` | Each package has a `.snupkg`; the `Surly.Surl.Api` `.nupkg` holds no `.pdb` (the tool `.nupkg` files keep theirs); every Surl DLL has a PDB at the same path; each PDB is portable (starts with `BSJB`); the PDB id equals the DLL's CodeView id | `pwsh ./Test-NuGetSymbolPackages.ps1 -PackageDirectory nupkg -Version 0.0.0-test` |
| `Test-SourceLinkInPackages.ps1` | The `.nuspec` `<repository>` names the repository and `-Commit`; each Surl PDB has one Source Link record whose every URL is on `raw.githubusercontent.com` at that commit; no document is unmapped (unless its source is embedded). With `-FetchOne` it downloads one mapped file and compares its hash with the PDB's | `pwsh ./Test-SourceLinkInPackages.ps1 -PackageDirectory nupkg -Version 0.0.0-test -Commit (git rev-parse HEAD)` (add `-FetchOne` only for a commit pushed to GitHub) |

Run the pack commands above first. Each script also has `-SelfTest`, which runs its checks over in-memory fixtures and proves each negative
case; it needs no package and runs on any operating system.

## Test B, native: `.pdb`, `.dbg`, `.dSYM`

The native build writes each platform's own symbol format beside the binary:

| Platform | Binary | Symbol file | Identity matched |
| --- | --- | --- | --- |
| Windows | `surl.exe`, a PE file | `surl.pdb`, a Microsoft MSF 7.00 PDB (not a portable PDB) | PE CodeView GUID and age against the `.pdb` |
| Linux | `surl`, a stripped ELF file with a `.gnu_debuglink` | `surl.dbg`, an ELF file holding only debug sections | ELF build id (`.note.gnu.build-id`) against the `.dbg`, and the debuglink names it |
| macOS | `surl`, a Mach-O file (stripped) | `surl.dSYM`, a bundle directory | Mach-O `LC_UUID` against the UUID in `surl.dSYM/Contents/Resources/DWARF/surl` |

The same holds for `surl-mcp`. Each release carries the symbols as separate archives (`DOWNLOAD.md`, "Symbol archives"):
`surl-symbols-<rid>` and `surl-mcp-symbols-<rid>`, `.zip` for the two Windows identifiers and `.tar.gz` for the other four, 12 files in all, each holding the
symbol file and a `SYMBOLS.txt` that names the build id or GUID, the version and the commit, and each listed in `SHA256SUMS`. Download one only to
debug, then put the symbol file beside the binary (a `.dSYM` stays a directory).

Opening a native binary:

| Debugger | How |
| --- | --- |
| WinDbg | Open `surl.exe` with `.sympath` set to the folder holding `surl.pdb`; `lm` shows the module with private symbols |
| Visual Studio | File > Open > Project/Solution, choose `surl.exe`; the Modules window shows "Symbols loaded" |
| gdb | `gdb ./surl` with `surl.dbg` beside it; then `info files`, `break main`, `run --version`, `bt`, `disassemble` |
| lldb | `lldb ./surl`, `target symbols add surl.dSYM`, `image lookup -n main`, `breakpoint set -n main`, `run --version`, `bt`, `disassemble` |

Source lines show only when the source path points at a checkout of the release's tag; otherwise the debugger names the file and line.

Disassembly without a debugger: `dumpbin /disasm:nobytes /section:.text surl.exe` on Windows (Visual Studio's `dumpbin`),
`objdump -d surl` on Linux, `otool -tv surl` on macOS.

Checked by machine:

| Script | Checks | Local command |
| --- | --- | --- |
| `Test-NativeSymbols.ps1` | The identity match in the table above, then that disassembly produces instructions (`dumpbin`, `objdump` or `otool` must be installed; a missing one fails naming it) | `pwsh ./Test-NativeSymbols.ps1 -Binary publish/surl.exe -SymbolFile publish/surl.pdb` (Linux: `publish/surl` and `publish/surl.dbg`; macOS: `publish/surl` and `publish/surl.dSYM`; the symbol file defaults to the one beside the binary) |
| `Test-AotConsumer.ps1` | Seven steps on the AOT consumer: the packed package is present; the local feed holds only it; native publish with warnings as errors and no `IL`, `NETSDK`, `NU` or `ILC` warning line; the executable runs and prints `AotConsumer ok`; no `.dll` beside it and its symbol file exists; `Test-NativeSymbols.ps1` passes on it; the debugger session below | `pwsh ./Test-AotConsumer.ps1 -PackageDirectory nupkg -Version 0.0.0-test -RuntimeIdentifier win-x64` (pack `Surly.Surl.Api` into `nupkg` first; it writes the consumer's `packages-local`, `bin` and `obj`) |
| `Test-NativeDebugSession.ps1` | A batch gdb (Linux), lldb (macOS) or cdb (Windows) session stops at the `// debug-line` line of the consumer's `Program.cs` using the native symbols alone and finds a backtrace frame at that file and line. Exit 0 passed, 1 failed, 2 skipped (no debugger installed; a skip is never a pass; `-RequireDebugger` turns it into a failure) | `pwsh ./Test-NativeDebugSession.ps1 -Binary publish/AotConsumer -SymbolFile publish/AotConsumer.dbg -SourceFile Application/Surl.Api.AotConsumer/Program.cs` |

`-SelfTest` exists on all three scripts and needs neither a binary nor a debugger. `Test-AotConsumer.ps1` runs `Test-NativeDebugSession.ps1` as its step 7 and
without `-RequireDebugger` and with no debugger installed prints `skipped` for that step and still ends `exit 0` (`aot consumer ok (debugger session skipped: no debugger installed)`); only `Test-NativeDebugSession.ps1` itself exits 2. `-RequireDebugger` turns the skip into a failure.

## The AOT consumer

`Application/Surl.Api.AotConsumer` is a validation program, not a library: outside `Surl.slnx`, with its own empty `Directory.Build.props`,
`Directory.Build.targets` and `Directory.Packages.props` so nothing from the repository root applies, no `ProjectReference`, and a
`PackageReference` to `Surly.Surl.Api` at `-p:SurlApiVersion=<version>` (the build fails without it). Its `nuget.config` maps `Surly.*` to the local
`packages-local` feed only, and everything else (the ILCompiler and runtime packs) to nuget.org. It starts an HTTP server on `127.0.0.1:0`, reads a seeded file,
puts a file through `server.Files`, resets, checks the recorded exchanges and prints `AotConsumer ok`. `PackageDependencyTests` and `AotPolicyTests`
skip the folder by name.

## What CI checks, and where

| Workflow, job | Runs | When |
| --- | --- | --- |
| `ci.yml`, `Build and test` (job `test`) | The fast suite, which holds `AotPolicyTests` and the repository's other policy tests | Every push and pull request, three operating systems |
| `ci.yml`, job `native-symbols` | `Test-NativeSymbols.ps1 -SelfTest`, then the check on the published `surl` and `surl-mcp` for `linux-x64`, `linux-arm64`, `osx-x64` and `osx-arm64` | Only a `workflow_dispatch` with the `native_symbols` input true (other jobs then skip) |
| `ci.yml`, job `native-debug-session` | Probes which debuggers each runner image has, packs `Surly.Surl.Api`, runs `Test-AotConsumer.ps1 -RequireDebugger` on all six runtime identifiers | Only a `workflow_dispatch` with the `debug_session` input true |
| `release.yml`, `publish` (one leg per runtime identifier) | `Test-PublishedSurl.ps1`; then `Test-NativeSymbols.ps1` on `surl` and `surl-mcp`; archives `surl-symbols-<rid>` and `surl-mcp-symbols-<rid>` | Every release run: a tag, a pull request touching what it builds, the weekly schedule and a manual dispatch. A pull request changing no release or build file has no `osx-x64` leg, here or in `aot-consumer` (ADR-0085 amendment 1) |
| `release.yml`, `pack` | The three packs, the structural package check, `Test-NuGetSymbolPackages.ps1` and `Test-SourceLinkInPackages.ps1 -Commit $GITHUB_SHA` | Same |
| `release.yml`, `aot-consumer` (six legs, `fail-fast: false`) | `Test-AotConsumer.ps1 -RequireDebugger` on each runtime identifier, against the `pack` job's package | Same |
| `release.yml`, `release` | `needs: [publish, fast-tests, conformance, pass-rate, pack, aot-consumer]`, so one red job means no GitHub release and no nuget.org push; then checksums, the release, one `Test-SourceLinkInPackages.ps1 -FetchOne`, and the nuget.org push | Only a `v*` tag; a dry run publishes nothing |

The `ci.yml` jobs are dispatch-gated on purpose: a normal push runs neither. Use `.claude/skills/task-board/dispatch-workflow.ps1` or
`gh workflow run ci.yml -f native_symbols=true` (or `-f debug_session=true`) on a pushed branch to run them.

## Checked by machine in CI / Checked by hand

The nine items of Stewart's 2026-12-17 requirement, in the order ADR-0229 records them.

| # | Requirement item | Checked by machine in CI | Checked by hand |
| --- | --- | --- | --- |
| 1 | Every library is AOT-compatible | `IsAotCompatible` and `VerifyAotCompatibility` in the build; `AotPolicyTests` (project rules and source rules) in the fast suite | None |
| 2 | Source debugging is preserved (deterministic builds, portable PDBs, Source Link) | `pack`: `Test-NuGetSymbolPackages.ps1` (PDB id equals DLL id), `Test-SourceLinkInPackages.ps1` (Source Link at the commit); `release`: `-FetchOne` (see "Not yet proved") | Stepping in a debugger; no walk-through has been done |
| 3 | Only the hosts publish native | `AotPolicyTests` (`PublishAot` only in `Surl.Console` and `Surl.Mcp`; the consumer is excluded by name) (the consumer sets `PublishAot` in its own project file) | None |
| 4 | Native debug symbols per platform | `publish`: `Test-NativeSymbols.ps1` per binary; the `ILLinkTreatWarningsAsErrors`/`IlcTreatWarningsAsErrors` settings fail a native publish on any warning | Opening them in WinDbg, Visual Studio, gdb or lldb; no walk-through has been done |
| 5 | Packages carry a `.snupkg` and Source Link | `pack`: `Test-NuGetSymbolPackages.ps1`, `Test-SourceLinkInPackages.ps1` | That Visual Studio finds them on nuget.org's symbol server; possible only after a release has pushed them, and none has |
| 6 | A Native AOT consumer of the generated package | `aot-consumer`: `Test-AotConsumer.ps1` steps 1 to 6 on six runtime identifiers | None |
| 7 | Managed (Test A) and native (Test B) debugging validated separately | `aot-consumer` step 7 and `native-debug-session`: a batch debugger stops at `Program.cs:17` (the `// debug-line` line) on all six images | Interactive stepping, breakpoints, source windows and disassembly in Visual Studio, VS Code, WinDbg, gdb and lldb, one walk-through per platform; none has been done |
| 8 | A release gate | `release` `needs` every job above | None |
| 9 | Native AOT limitations documented | This page; a reader checks it | Review |

## Native AOT limitations

- **Serialization.** Reflection-based `System.Text.Json` needs a source-generated context. Surl's production code passes metadata to every
  `JsonSerializer` call, and `AotPolicyTests` fails a call that does not. Your own app that serializes types in or through `Surl.Api` needs the same.
- **No plug-ins by `Assembly.Load`.** Native AOT cannot load an assembly at run time, so a protocol server or store reaches `Surl.Api` as a registered
  object (`ProtocolServers` and `Stores` on `SurlServerOptions`), compiled into the app, never found by scanning.
- **No `Reflection.Emit`**, `DynamicMethod` or compiled expression trees. `AotPolicyTests` fails them in production code.
- **`Surl.Api` is managed.** The package holds IL, not native code. An app consumes it from source with `PublishAot=true`; see
  [`Application/Surl.Api/README.md`](../../Application/Surl.Api/README.md), "Using Surl.Api from a Native AOT app".
- **Symbols are not in the binary.** A released native `surl` is stripped; its symbols exist only in the separate `surl-symbols-<rid>` archive of the same
  release, and a rebuild does not reproduce them byte for byte. Keep the archive that matches the binary you ship. `Test-NativeSymbols.ps1` proves the pair matches
  before the release is made.
- **A portable PDB is no use for native frames.** It maps IL to source; a native stack frame needs the `.pdb`, `.dbg` or `.dSYM`.
- **An optimized native build shows inlined code.** Release native code is optimized, so a breakpoint may land in an inlined callee,
  variables may be optimized away and stepping may skip lines. Expect it; it is not a symbol fault.
- **No cross-compiling between operating systems.** Each native binary is built on a runner of its own operating system.

## Not yet proved

A dry run of `release.yml` never runs the `release` job, because it needs a `v*` tag. The release of `v0.4.0-preview.32` (run 51466256310) ran it and proved
the steps that no dry run could:

- the nuget.org push sent all three `.snupkg` files. Each went with its `.nupkg`; the second push, by name, then answered "already exists";
- `SHA256SUMS` lists that release's 26 files, the three `.snupkg` files among them. A release with every platform has 30; this one has no `osx-arm64` files;
- the `-FetchOne` step passed;
- Visual Studio finds the symbols on nuget.org's symbol server and the source through Source Link (the table below).

Still not proved: the debugger steps listed as not run below.

Also not proved on every platform by this machine: Linux and macOS behaviour of `Test-NativeSymbols.ps1` and `Test-NativeDebugSession.ps1` was proved by
CI runs 50201895481 and 50209496236, not locally; `-SelfTest` runs anywhere.

## Last manual debugging walk-through

Done by Claude for BL-2937 with real debuggers driven by scripts, on the files of the release. No person has yet done it by hand.

| Date | Release tag | Platform | Test A, managed | Test B, native | Debugger |
| --- | --- | --- | --- | --- | --- |
| 2026-12-24 | `v0.4.0-preview.32` | Windows x64 | Pass | Pass | A: Visual Studio Community 2026. B: `cdb` 10.0.28000 |
| 2026-12-24 | `v0.4.0-preview.32` | Linux x64 (Ubuntu 24.04 container) | Not run | Pass | B: `gdb` |

- **Test A, Windows.** A console project with the package from nuget.org, in Debug and in Release: step into `SurlServer.StartAsync` showed the source
  downloaded for the tag's commit, a breakpoint set in that downloaded file was hit, and a breakpoint on a method of the bundled
  `Surl.Composition.UnitLibrary` stopped there. Stepping into that assembly's source and the Disassembly window were checked in Debug only. The symbol
  server was given through `_NT_SYMBOL_PATH`, not the Symbols options page.
- **Test B, Windows.** `lm` shows private pdb symbols; breakpoints on `wmain` and on `CommandLineRunner.ComposeVersionText` were hit, with a named stack,
  disassembly, and source lines from the tag's source while stepping.
- **Test B, Linux.** `break main`, `bt` with named frames, `disassemble`, and `list` with `set substitute-path /_ <source of the tag>` all worked.
- **Seen, and expected.** A breakpoint set by name on an `async` method stopped where the debugger showed no source line. The .NET runtime's own native
  source is not in Surl's source, so stepping out into it shows a file name and line only.
- **Not run.** Test A on Linux and macOS; Test B on macOS, Windows arm64 and Linux arm64; VS Code, WinDbg's window and `lldb`; Visual Studio on the native
  `surl.exe`; an IL decompiler.
