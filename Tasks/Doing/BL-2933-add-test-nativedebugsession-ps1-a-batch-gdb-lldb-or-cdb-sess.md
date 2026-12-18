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
completed:
---
# BL-2933 — Add Test-NativeDebugSession.ps1, a batch gdb, lldb or cdb session that stops at a source line of the native consumer, and call it from Test-AotConsumer.ps1

## Goal

Where a command-line debugger is installed, `Test-NativeDebugSession.ps1` runs it in batch mode against the published consumer, stops at a named line of `Program.cs` using only the native symbols, and the check is part of `Test-AotConsumer.ps1`; where none is installed it says so and does not pretend.

## Context

ADR-0229 decision 3 says a stepping and breakpoint session is manual unless "a batch debugger session where gdb, lldb or cdb is on the runner". This task finds out and scripts it. First measure which exist on the runner images this repository uses (`windows-latest`, `windows-11-arm`, `ubuntu-22.04`, `ubuntu-22.04-arm`, `macos-15-intel`, `macos-latest`): read the image README tool lists (https://github.com/actions/runner-images) and record, per image, whether `gdb`, `lldb` and `cdb` are present and the version; if the list does not settle it, install is allowed only from the image's own package manager (`apt-get install gdb` on Ubuntu is fine; Xcode's `lldb` ships with the command line tools; Debugging Tools for Windows is not on the images, so Windows is manual and the script exits with status `skipped`, not 0 or 1). Script per platform: gdb `-batch -ex "break Program.cs:<line>" -ex run -ex bt` with the `.dbg` loaded through `.gnu_debuglink` (or `-ex "symbol-file"`), lldb `-b -o "breakpoint set -f Program.cs -l <line>" -o run -o "bt"` with the `.dSYM`. Pick a line in the consumer's `Program.cs` that a NativeAOT build keeps as a sequence point (a call line), and make the consumer print nothing that depends on the debugger. A pass is the backtrace containing `Program.cs:<line>`; exit codes 0 pass, 1 fail, 2 skipped with a printed reason. `Test-AotConsumer.ps1` calls it after the symbol check and treats 2 as `skipped` (printed, never a pass), and a `-RequireDebugger` switch turns 2 into a failure. Edit `Application/Surl.Api.AotConsumer/Program.cs` only if a line number must be stable, via a named `// debug-line` comment the script finds; that file is the one exception to this task's touches and is named in the Log.

## Acceptance criteria

- [ ] The Log holds a table of the six runner images with whether gdb, lldb and cdb are available and how that was established (README link or CI output).
- [ ] `-SelfTest` runs the output parsers over fixture backtraces from gdb and lldb, including one that stops in the wrong file and one with no frame.
- [ ] On the platforms with a debugger, a CI run of the `aot-consumer` job (BL-2935) shows the session pass; if that job has not landed, the Log says the live proof is BL-2935's and `Notes` names the command it runs.
- [ ] On Windows, where no debugger is installed, the script exits 2 with the reason and `Test-AotConsumer.ps1` prints `skipped`, and the Log says Test B's debugger step on Windows is manual (BL-2937).
- [ ] `-RequireDebugger` makes a skipped session exit 1.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
