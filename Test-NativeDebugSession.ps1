<#
.SYNOPSIS
    Runs a batch command-line debugger session against a published native-AOT binary, stops at a
    named line of its Program.cs using only the native symbols, and checks the backtrace
    (ADR-0229, decision 3; requirement NFR-021).

.DESCRIPTION
    The debugger is gdb on Linux, lldb on macOS and cdb (Debugging Tools for Windows) on Windows.
    The session sets a breakpoint at <SourceFile's name>:<Line>, runs the binary, stops there, prints
    the backtrace, the source around the stop and the disassembly at the stop, and exits. The binary
    never prints anything that depends on the debugger.

    Exit codes, which Test-AotConsumer.ps1 reads:
      0  passed  - a backtrace frame is at <SourceFile's name>:<Line>.
      1  failed  - the debugger ran but no frame is at that line (the output says why: no frame at
                   all, or frames in another file or another line), or the session timed out, or
                   -RequireDebugger was given and no debugger is installed.
      2  skipped - no debugger is installed here. A reason is printed. A skip is never a pass.

    The line comes from -Line, or else from the one line of -SourceFile that ends in "// debug-line".

.PARAMETER Binary
    The published native executable.

.PARAMETER SymbolFile
    Its symbol file (.pdb, .dbg or .dSYM). It must sit beside the binary, where the debugger finds it.

.PARAMETER SourceFile
    The Program.cs the breakpoint names. Only its file name goes to the debugger; its text is read
    to find the "// debug-line" line when -Line is not given.

.PARAMETER Line
    The line of SourceFile to stop at. Defaults to the "// debug-line" line.

.PARAMETER Debugger
    auto (gdb on Linux, lldb on macOS, cdb on Windows), or one of gdb, lldb, cdb to force that one.
    Naming a debugger that is not installed here is a skip.

.PARAMETER RequireDebugger
    Turns a skip into a failure (exit 1).

.PARAMETER SelfTest
    Runs the output parser over fixture backtraces and exits 0 or 1.

.EXAMPLE
    pwsh ./Test-NativeDebugSession.ps1 -Binary publish/AotConsumer -SymbolFile publish/AotConsumer.dbg -SourceFile Application/Surl.Api.AotConsumer/Program.cs

.EXAMPLE
    pwsh ./Test-NativeDebugSession.ps1 -SelfTest
#>
[CmdletBinding(DefaultParameterSetName = 'Check')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Check')] [string] $Binary,
    [Parameter(Mandatory, ParameterSetName = 'Check')] [string] $SymbolFile,
    [Parameter(Mandatory, ParameterSetName = 'Check')] [string] $SourceFile,
    [Parameter(ParameterSetName = 'Check')] [int] $Line = 0,
    [Parameter(ParameterSetName = 'Check')] [ValidateSet('auto', 'gdb', 'lldb', 'cdb')] [string] $Debugger = 'auto',
    [Parameter(ParameterSetName = 'Check')] [switch] $RequireDebugger,
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')] [switch] $SelfTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$SessionTimeoutSeconds = 120
$DebugLineMarker = '// debug-line'

# A source position in a backtrace frame: "Program.cs:12" (gdb, lldb), "Program.cs:12:5" (lldb with
# a column) or "[C:\x\Program.cs @ 12]" (cdb).
$PositionPattern = '(?<file>[^\s:\[\]()`''"]*?[^\s:\[\]()`''"\\/]+\.cs)(?:\s+@\s+|:)(?<line>\d+)'
# The lines that are one backtrace frame of each debugger.
$FramePatterns = @{
    gdb  = '^\s*#\d+\s'
    lldb = '^\s*\*?\s*frame\s+#\d+:'
    cdb  = '^\s*(?:[0-9a-fA-F`]+\s+){1,3}\S+!\S+'
}

function Fail([string] $why) { throw $why }

# The 1-based line of the one "// debug-line" marker in the source text, or Fail.
function Find-DebugLine([string[]] $sourceLines) {
    $found = @(for ($index = 0; $index -lt $sourceLines.Count; $index++) {
            if ($sourceLines[$index].TrimEnd().EndsWith($DebugLineMarker, [StringComparison]::Ordinal)) { $index + 1 }
        })
    if ($found.Count -ne 1) { Fail "SourceFile must hold exactly one line ending in '$DebugLineMarker'; it holds $($found.Count)." }
    return [int] $found[0]
}

# $null when some backtrace frame is at $sourceName:$expectedLine, otherwise what is wrong.
function Get-BacktraceProblem([string] $debuggerName, [string[]] $outputLines, [string] $sourceName, [int] $expectedLine) {
    # cdb wraps a frame's "[path @ line]" onto the next output line; put it back on its frame.
    $joined = [System.Collections.Generic.List[string]]::new()
    foreach ($outputLine in $outputLines) {
        if ($debuggerName -eq 'cdb' -and $joined.Count -gt 0 -and $outputLine -match '^\s*\[.*\s@\s\d+\]\s*$') { $joined[$joined.Count - 1] += " $($outputLine.Trim())" }
        else { $joined.Add($outputLine) }
    }
    $frames = @($joined | Where-Object { $_ -match $FramePatterns[$debuggerName] })
    if ($frames.Count -eq 0) { return 'the output holds no backtrace frame (the breakpoint was not hit).' }
    $positions = @($frames | ForEach-Object {
            if ($_ -match $PositionPattern) { [pscustomobject]@{ File = Split-Path $Matches['file'] -Leaf; Line = [int] $Matches['line'] } }
        })
    foreach ($position in $positions) {
        if ($position.File -ceq $sourceName -and $position.Line -eq $expectedLine) { return $null }
    }
    if ($positions.Count -eq 0) { return "no backtrace frame names a source file; expected $sourceName`:$expectedLine." }
    $seen = ($positions | ForEach-Object { "$($_.File):$($_.Line)" }) -join ', '
    return "no backtrace frame is at $sourceName`:$expectedLine; frames are at $seen."
}

function Invoke-SelfTest {
    $source = @('using Surl.Api;', 'var a = 1;', 'await using var server = await Start(); // debug-line', 'return 0;')
    $gdbRight = @('Breakpoint 1, 0x0000000000412345 in <Main>$ () at Program.cs:3', '#0  0x0000000000412345 in <Main>$ () at /src/Program.cs:3', '#1  0x0000000000401000 in main ()')
    $gdbWrongFile = @('#0  0x0000000000412345 in System.Net.Sockets.Socket.Bind () at Socket.cs:77', '#1  0x0000000000401000 in main ()')
    $gdbWrongLine = @('#0  0x0000000000412345 in <Main>$ () at Program.cs:9')
    $gdbNoFrame = @('Breakpoint 1 (Program.cs:3) pending.', 'AotConsumer ok', '[Inferior 1 (process 4242) exited normally]', 'No stack.')
    $lldbRight = @('(lldb) bt', '* thread #1, name = ''AotConsumer'', stop reason = breakpoint 1.1', '  * frame #0: 0x0000000100003f10 AotConsumer`<Main>$ + 48 at Program.cs:3:5', '    frame #1: 0x00007fff2000 dyld`start + 1')
    $lldbWrongFile = @('* thread #1, stop reason = breakpoint 1.1', '  * frame #0: 0x0000000100003f10 AotConsumer`Socket.Bind + 4 at Socket.cs:77:1')
    $lldbNoFrame = @('(lldb) breakpoint set -f Program.cs -l 3', 'Breakpoint 1: no locations (pending).', 'Process 4242 exited with status = 0 (0x00000000)', 'error: Command requires a process which is currently stopped.')
    $cdbRight = @('Breakpoint 0 hit', 'Child-SP          RetAddr               Call Site', '000000a1`2b3ff8f0 00007ff6`1a2b3c4d     AotConsumer!AotConsumer_Program___Main___d__0__MoveNext+0x15f ', '[C:\src\Program.cs @ 3]', '000000a1`2b3ff950 00007ffa`00000000     AotConsumer!wmain+0xb0')
    $cdbNoFrame = @('Unable to insert breakpoint 0 at 00007ff6`1a2b3c4d', 'ntdll!NtTerminateProcess+0x14', '^ No stack.')
    $expectations = @(
        @{ Name = 'debug-line is found'; Actual = (Find-DebugLine $source); Expected = 3 },
        @{ Name = 'gdb stop at the line'; Actual = (Get-BacktraceProblem 'gdb' $gdbRight 'Program.cs' 3); Expected = $null },
        @{ Name = 'gdb stop in another file'; Actual = [bool] (Get-BacktraceProblem 'gdb' $gdbWrongFile 'Program.cs' 3); Expected = $true },
        @{ Name = 'gdb stop at another line'; Actual = [bool] (Get-BacktraceProblem 'gdb' $gdbWrongLine 'Program.cs' 3); Expected = $true },
        @{ Name = 'gdb with no frame'; Actual = [bool] (Get-BacktraceProblem 'gdb' $gdbNoFrame 'Program.cs' 3); Expected = $true },
        @{ Name = 'lldb stop at the line'; Actual = (Get-BacktraceProblem 'lldb' $lldbRight 'Program.cs' 3); Expected = $null },
        @{ Name = 'lldb stop in another file'; Actual = [bool] (Get-BacktraceProblem 'lldb' $lldbWrongFile 'Program.cs' 3); Expected = $true },
        @{ Name = 'lldb with no frame'; Actual = [bool] (Get-BacktraceProblem 'lldb' $lldbNoFrame 'Program.cs' 3); Expected = $true },
        @{ Name = 'cdb stop at the line'; Actual = (Get-BacktraceProblem 'cdb' $cdbRight 'Program.cs' 3); Expected = $null },
        @{ Name = 'cdb stop at another line'; Actual = [bool] (Get-BacktraceProblem 'cdb' $cdbRight 'Program.cs' 4); Expected = $true },
        @{ Name = 'cdb with no frame'; Actual = [bool] (Get-BacktraceProblem 'cdb' $cdbNoFrame 'Program.cs' 3); Expected = $true })
    $failures = [System.Collections.Generic.List[string]]::new()
    foreach ($expectation in $expectations) {
        if ($expectation.Actual -ne $expectation.Expected) { $failures.Add("'$($expectation.Name)': got '$($expectation.Actual)', expected '$($expectation.Expected)'.") }
        else { Write-Output "ok   $($expectation.Name)" }
    }
    $badSources = @(
        @{ Name = 'no marker'; Lines = @('none') },
        @{ Name = 'two markers'; Lines = @('a // debug-line', 'b // debug-line') })
    foreach ($bad in $badSources) {
        try { Find-DebugLine $bad.Lines | Out-Null; $failures.Add("Find-DebugLine accepted a source with $($bad.Name).") }
        catch { Write-Output "ok   source with $($bad.Name) is refused" }
    }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Output "FAIL $_" }
        exit 1
    }
    Write-Output 'self-test passed.'
    exit 0
}

# --- Finding the debugger and running the session ---------------------------------------------

# The path of the named debugger on this machine, or $null.
function Find-Debugger([string] $name) {
    $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    if ($name -ne 'cdb' -or -not $IsWindows) { return $null }
    # Debugging Tools for Windows is not on PATH; the Windows SDK puts it under the Windows Kits folder.
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10/Debuggers'
    $architecture = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
    foreach ($folder in $architecture, 'x64', 'x86') {
        $candidate = Join-Path $kits "$folder/cdb.exe"
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    return $null
}

function Get-DefaultDebuggerName {
    if ($IsWindows) { return 'cdb' }
    if ($IsMacOS) { return 'lldb' }
    return 'gdb'
}

# The debugger's arguments: stop at the line, run, show the backtrace, the source and the disassembly, quit.
function Get-DebuggerArguments([string] $name, [string] $binaryPath, [string] $sourceName, [int] $stopLine) {
    switch ($name) {
        'gdb' {
            return @('-batch', '-nx',
                '-ex', 'set pagination off',
                '-ex', 'handle SIGPIPE nostop noprint pass',
                '-ex', "break $sourceName`:$stopLine",
                '-ex', 'run',
                '-ex', 'bt',
                '-ex', 'info source',
                '-ex', 'list',
                '-ex', 'x/8i $pc',
                '--args', $binaryPath)
        }
        'lldb' {
            return @('-b', '-o', "breakpoint set -f $sourceName -l $stopLine", '-o', 'run', '-o', 'bt',
                '-o', 'source list', '-o', 'disassemble -c 8 -p', $binaryPath)
        }
        'cdb' {
            $symbolDirectory = Split-Path -Parent $binaryPath
            # No -g: -c runs at the initial break. -lines turns source lines on (".lines" would toggle them off).
            return @('-G', '-lines', '-y', $symbolDirectory,
                '-c', "bp ``$sourceName`:$stopLine``; g; k; lsa @`$ip; u @`$ip L8; q", $binaryPath)
        }
    }
}

# Runs the debugger and returns its combined output lines; Fail on a timeout.
function Invoke-DebuggerSession([string] $debuggerPath, [string[]] $debuggerArguments) {
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new($debuggerPath)
    foreach ($argument in $debuggerArguments) { $startInfo.ArgumentList.Add($argument) }
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.RedirectStandardInput = $true
    $process = [System.Diagnostics.Process]::Start($startInfo)
    $process.StandardInput.Close()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($SessionTimeoutSeconds * 1000)) {
        $process.Kill($true)
        Fail "the debugger session did not end within $SessionTimeoutSeconds seconds."
    }
    $process.WaitForExit()
    $text = $stdoutTask.GetAwaiter().GetResult() + [Environment]::NewLine + $stderrTask.GetAwaiter().GetResult()
    return @($text -split "`r?`n")
}

function Skip([string] $reason) {
    if ($RequireDebugger) {
        Write-Output "FAIL debugger session required but skipped: $reason"
        exit 1
    }
    Write-Output "skipped: $reason"
    exit 2
}

try {
    if ($SelfTest) { Invoke-SelfTest }

    $debuggerName = if ($Debugger -eq 'auto') { Get-DefaultDebuggerName } else { $Debugger }
    $debuggerPath = Find-Debugger $debuggerName
    if (-not $debuggerPath) { Skip "$debuggerName is not installed on this machine, so no debugger session was run." }

    foreach ($path in $Binary, $SymbolFile, $SourceFile) {
        if (-not (Test-Path -LiteralPath $path)) { Fail "'$path' does not exist." }
    }
    $stopLine = if ($Line -gt 0) { $Line } else { Find-DebugLine (Get-Content -LiteralPath $SourceFile) }
    $sourceName = Split-Path $SourceFile -Leaf
    $binaryPath = (Resolve-Path -LiteralPath $Binary).Path

    $arguments = Get-DebuggerArguments $debuggerName $binaryPath $sourceName $stopLine
    $output = Invoke-DebuggerSession $debuggerPath $arguments
    $problem = Get-BacktraceProblem $debuggerName $output $sourceName $stopLine
    if ($problem) {
        $tail = ($output | Select-Object -Last 40) -join [Environment]::NewLine
        Fail "$debuggerName session: $problem$([Environment]::NewLine)Debugger output (last lines):$([Environment]::NewLine)$tail"
    }
    # Show what the session printed, so a CI log holds the evidence.
    $output | Where-Object { $_.Trim() -and $_ -notmatch '^(ModLoad:|NatVis script|\(\w+\.\w+\): CLR exception)' } | ForEach-Object { Write-Output "  | $_" }
    Write-Output "ok   $debuggerName stopped at $sourceName`:$stopLine ($debuggerPath)"
    exit 0
} catch {
    Write-Output "FAIL $($_.Exception.Message)"
    exit 1
}
