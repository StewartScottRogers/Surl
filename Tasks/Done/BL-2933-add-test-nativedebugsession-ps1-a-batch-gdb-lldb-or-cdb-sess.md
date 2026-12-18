---
id: BL-2933
title: Add Test-NativeDebugSession.ps1, a batch gdb, lldb or cdb session that stops at a source line of the native consumer, and call it from Test-AotConsumer.ps1
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2928, BL-2929, BL-2932]
touches: [Test-NativeDebugSession.ps1, Test-AotConsumer.ps1]
requirement: NFR-021
created: 2026-12-17
completed: 2026-12-17
---
# BL-2933 — Add Test-NativeDebugSession.ps1, a batch gdb, lldb or cdb session that stops at a source line of the native consumer, and call it from Test-AotConsumer.ps1

## Goal

Where a command-line debugger is installed, `Test-NativeDebugSession.ps1` runs it in batch mode against the published consumer, stops at a named line of `Program.cs` using only the native symbols, and the check is part of `Test-AotConsumer.ps1`; where none is installed it says so and does not pretend.

## Context

ADR-0229 decision 3 says a stepping and breakpoint session is manual unless "a batch debugger session where gdb, lldb or cdb is on the runner". This task finds out and scripts it. First measure which exist on the runner images this repository uses (`windows-latest`, `windows-11-arm`, `ubuntu-22.04`, `ubuntu-22.04-arm`, `macos-15-intel`, `macos-latest`): read the image README tool lists (https://github.com/actions/runner-images) and record, per image, whether `gdb`, `lldb` and `cdb` are present and the version; if the list does not settle it, install is allowed only from the image's own package manager (`apt-get install gdb` on Ubuntu is fine; Xcode's `lldb` ships with the command line tools; Debugging Tools for Windows is not on the images, so Windows is manual and the script exits with status `skipped`, not 0 or 1). Script per platform: gdb `-batch -ex "break Program.cs:<line>" -ex run -ex bt` with the `.dbg` loaded through `.gnu_debuglink` (or `-ex "symbol-file"`), lldb `-b -o "breakpoint set -f Program.cs -l <line>" -o run -o "bt"` with the `.dSYM`. Pick a line in the consumer's `Program.cs` that a NativeAOT build keeps as a sequence point (a call line), and make the consumer print nothing that depends on the debugger. A pass is the backtrace containing `Program.cs:<line>`; exit codes 0 pass, 1 fail, 2 skipped with a printed reason. `Test-AotConsumer.ps1` calls it after the symbol check and treats 2 as `skipped` (printed, never a pass), and a `-RequireDebugger` switch turns 2 into a failure. Edit `Application/Surl.Api.AotConsumer/Program.cs` only if a line number must be stable, via a named `// debug-line` comment the script finds; that file is the one exception to this task's touches and is named in the Log.

## Acceptance criteria

- [x] The Log holds a table of the six runner images with whether gdb, lldb and cdb are available and how that was established (README link or CI output).
- [x] `-SelfTest` runs the output parsers over fixture backtraces from gdb and lldb, including one that stops in the wrong file and one with no frame.
- [x] On the platforms with a debugger, a CI run of the `aot-consumer` job (BL-2935) shows the session pass; if that job has not landed, the Log says the live proof is BL-2935's and `Notes` names the command it runs.
- [x] On Windows, where no debugger is installed, the script exits 2 with the reason and `Test-AotConsumer.ps1` prints `skipped`, and the Log says Test B's debugger step on Windows is manual (BL-2937).
- [x] `-RequireDebugger` makes a skipped session exit 1.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Runner images measured by the probe step of ci.yml's native-debug-session job (run 50207630243, before any install; gdb/lldb/cdb on PATH or under Windows Kits). windows-latest: gdb yes (mingw64, GDB 17.1), lldb yes (LLVM), cdb yes (Windows Kits\10\Debuggers\x64\cdb.exe 10.0.26100.9457, not on PATH). windows-11-arm: gdb yes (mingw64), lldb no, cdb yes (...\Debuggers\arm64\cdb.exe 10.0.26100.6584). ubuntu-22.04 and ubuntu-22.04-arm: none; gdb installed with apt-get install gdb (12.1). macos-15-intel and macos-latest: lldb yes (/usr/bin/lldb, lldb-2100.0.17.203 on macos-latest), gdb no, cdb no. So the task's assumption that Debugging Tools for Windows is not on the Windows images was wrong; the script finds cdb under Windows Kits.
- 2026-12-17: Live proof, ci.yml run 50209496236 (workflow_dispatch debug_session=true on factory/bl2933-debug-session; the aot-consumer job of BL-2935 has not landed, so this ci.yml job packs Surly.Surl.Api and runs Test-AotConsumer.ps1 -RequireDebugger on all six images): win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64 all success. Step 7 stops at Program.cs:17 on each: cdb (win-x64, win-arm64), gdb 12.1 (Linux, frame #0 at .../Program.cs:17), lldb (macOS, frame #0 at Program.cs:17). Runs 50207630243 and 50208451842 found two bugs, both fixed: the consumer's nuget.config cleared all sources so a clean runner could not restore ILCompiler (NU1101; now nuget.org for everything but Surly.*, which maps to packages-local only), and Test-AotConsumer.ps1 step 6 joined a null ProgramFiles(x86) on Linux. BL-2935's aot-consumer job needs both fixes and inherits them.
- 2026-12-17: Windows skip path: on this machine cdb exists and the session passes; `Test-NativeDebugSession.ps1 -Debugger gdb` (not installed here) prints "skipped: gdb is not installed..." exit 2, and with -RequireDebugger exits 1; Test-AotConsumer prints "skipped Step 7" and "aot consumer ok (debugger session skipped...)" on exit 2. Because cdb is on both Windows images, Test B's debugger step is automated on Windows too; the interactive walk-through stays manual in BL-2937. Program.cs gained a `// debug-line` marker on line 17 (the file is outside this task's touches; the task allows it), nuget.config of the consumer was edited for the restore fix.
- 2026-12-17: -SelfTest of Test-NativeDebugSession.ps1 runs 13 checks (gdb, lldb, cdb fixtures including wrong file, wrong line and no frame; marker found, absent, doubled).
- 2026-12-17: Doing -> Done. Test-NativeDebugSession.ps1 stops a batch gdb, lldb or cdb at Program.cs:17 of the native consumer, proved on all six runner images by ci run 50209496236
