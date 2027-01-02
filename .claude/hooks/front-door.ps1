# The front door of Surl's hooks (compatibility standard, rules 1, 2, 3 and 5). Every hook entry in
# .claude/settings.json calls this, and this should almost never change.
#
# It checks that <Hook>.ps1 beside it is there and parses, starts it as a separate process with the same
# payload, and passes on what it wrote. On any failure (missing, does not parse, throws, exits with a
# failure code, or does not finish in -Seconds) it says which hook is off line, why, and how to update it
# or turn it off, and exits 0, so the tool call carries on. Only a hook started with -CanRefuse (a guard)
# may exit 2, which refuses the tool call; that exit code and its reason are passed on unchanged.
#
# After three failures in a row a hook is off: it is not run, and the front door says so, until the hook
# script, this script or Claude Code changes, or its failure file is deleted. A hook that says itself that
# it "<Hook> is off line" has failed too. The count is in darkfactory\surl-hook-failures under
# LOCALAPPDATA; a count that cannot be read or saved counts as none, so the hook runs.
param(
    [Parameter(Mandatory = $true)][string]$Hook,
    [int]$Seconds = 25,
    [switch]$CanRefuse
)

$ErrorActionPreference = 'Stop'
$eventName = ''
$toolsOff = 'darkfactory\tools-off under LOCALAPPDATA'
$localData = ''
$failureFile = ''

function Write-Bytes([System.IO.Stream]$Stream, [byte[]]$Bytes) {
    $Stream.Write($Bytes, 0, $Bytes.Length)
    $Stream.Flush()
}

# The failure file of this hook as it is now: a changed script, front door or Claude Code names another one.
function Get-FailureFile {
    $content = New-Object System.IO.MemoryStream
    foreach ($path in $PSCommandPath, (Join-Path $PSScriptRoot "$Hook.ps1")) {
        if ([System.IO.File]::Exists($path)) {
            $bytes = [System.IO.File]::ReadAllBytes($path)
            $content.Write($bytes, 0, $bytes.Length)
        }
        $content.WriteByte(0)
    }
    $release = if ($env:AI_AGENT -match '^claude-code_(\d+-\d+-\d+)') { $Matches[1] } else { '' }
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($release)
    $content.Write($bytes, 0, $bytes.Length)
    $hash = [System.Security.Cryptography.SHA256]::Create().ComputeHash($content.ToArray())
    $name = "$Hook-$([System.BitConverter]::ToString($hash, 0, 8).Replace('-', '').ToLowerInvariant()).json"
    return Join-Path $localData "darkfactory/surl-hook-failures/$name"
}

# How many times in a row it has failed, as saved. Version 1 is the only form so far.
function Get-FailureCount {
    try {
        $saved = [System.IO.File]::ReadAllText($failureFile) | ConvertFrom-Json
        if ($saved.version -eq 1) { return [int]$saved.failures }
    }
    catch { } # No file, or one that cannot be read: no failures.
    return 0
}

function Add-Failure {
    try {
        $count = (Get-FailureCount) + 1
        $null = [System.IO.Directory]::CreateDirectory((Split-Path $failureFile -Parent))
        [System.IO.File]::WriteAllText($failureFile, (ConvertTo-Json @{ version = 1; failures = $count } -Compress))
    }
    catch { } # A count that cannot be saved must not stop the tool call.
}

function Clear-Failures {
    try { if ([System.IO.File]::Exists($failureFile)) { [System.IO.File]::Delete($failureFile) } }
    catch { } # A count that cannot be cleared must not stop the tool call.
}

function Get-Effect {
    if ($CanRefuse) { return ' This tool call was not checked by it.' }
    if ($eventName -eq 'SessionStart') { return ' The checkout may NOT be updated.' }
    return ''
}

# Says why the hook did not do its work.
function Write-HookMessage([string]$Message) {
    $answer = @{ systemMessage = $Message }
    # Only a session start also puts it where Claude reads it, so that Claude settles the checkout.
    if ($eventName -eq 'SessionStart') { $answer.hookSpecificOutput = @{ hookEventName = $eventName; additionalContext = $Message } }
    Write-Output (ConvertTo-Json $answer -Compress)
}

try {
    $localData = if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { Join-Path $HOME '.local/share' }
    $toolsOff = Join-Path $localData 'darkfactory/tools-off'

    $payload = New-Object System.IO.MemoryStream
    if ([Console]::IsInputRedirected) { [Console]::OpenStandardInput().CopyTo($payload) }
    try {
        $text = [System.Text.Encoding]::UTF8.GetString($payload.ToArray()).TrimStart([char]0xFEFF)
        $eventName = [string]($text | ConvertFrom-Json).hook_event_name
    }
    catch { } # The hook itself reports a payload it cannot read.

    try { $failureFile = Get-FailureFile }
    catch { } # Without a failure file nothing is counted and the hook runs.
    if ($failureFile -and (Get-FailureCount) -ge 3) {
        if (Test-Path -LiteralPath $toolsOff -PathType Leaf -ErrorAction SilentlyContinue) { exit 0 }
        Write-HookMessage "$Hook is off: it failed three times in a row, so it was not run.$(Get-Effect) Claude Code works as normal. It turns on again when its script or Claude Code changes (to update it, run `"git pull --ff-only`" in the checkout); to reset it now, delete the file $failureFile. To turn off all our hooks, create the file $toolsOff."
        exit 0
    }

    $script = Join-Path $PSScriptRoot "$Hook.ps1"
    if (-not (Test-Path -LiteralPath $script -PathType Leaf)) { throw "its script $script is missing." }
    $tokens = $null
    $parseErrors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($script, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors) { throw "its script does not parse, line $($parseErrors[0].Extent.StartLineNumber): $($parseErrors[0].Message)" }

    # Without this, .NET Framework would put a byte-order mark before the payload.
    if ([Console]::InputEncoding.GetPreamble().Length) { [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false) }

    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = (Get-Process -Id $PID).Path
    $start.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$script`""
    $start.WorkingDirectory = (Get-Location).ProviderPath
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($start)

    $written = New-Object System.IO.MemoryStream
    $complained = New-Object System.IO.MemoryStream
    $copies = [System.Threading.Tasks.Task[]]@(
        $process.StandardOutput.BaseStream.CopyToAsync($written),
        $process.StandardError.BaseStream.CopyToAsync($complained))
    try {
        Write-Bytes $process.StandardInput.BaseStream $payload.ToArray()
        $process.StandardInput.Close()
    }
    catch { } # A hook that ended without reading its payload; its exit code tells what happened.

    if (-not $process.WaitForExit($Seconds * 1000)) {
        # The whole tree, so that a git or dotnet the hook started does not outlive it.
        if ($env:SystemRoot) { $null = & "$env:SystemRoot\System32\taskkill.exe" /PID $process.Id /T /F } else { $process.Kill() }
        throw "it did not finish within $Seconds seconds and was stopped."
    }
    # Bounded, because a process the hook left behind can hold these pipes open.
    $null = [System.Threading.Tasks.Task]::WaitAll($copies, 2000)

    $code = $process.ExitCode
    if ($code -ne 0 -and -not ($CanRefuse -and $code -eq 2)) {
        $said = ([Console]::OutputEncoding.GetString($complained.ToArray()) -replace '\s+', ' ' -replace ' At \S.*?:\d+ char:\d+.*$', '').Trim()
        if ($said.Length -gt 300) { $said = $said.Substring(0, 300) }
        throw "its script failed with exit code $code. $said"
    }

    if ([System.Text.Encoding]::UTF8.GetString($written.ToArray()).Contains("$Hook is off line")) { Add-Failure }
    else { Clear-Failures }

    Write-Bytes ([Console]::OpenStandardOutput()) $written.ToArray()
    Write-Bytes ([Console]::OpenStandardError()) $complained.ToArray()

    # A Claude Code newer than the tested one keeps working; say so once, when a session starts.
    if ($eventName -eq 'SessionStart' -and $env:AI_AGENT -match '^claude-code_(\d+)-(\d+)-(\d+)') {
        $running = [version]"$($Matches[1]).$($Matches[2]).$($Matches[3])"
        try {
            $tested = [version](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'tested-claude-code.txt') -TotalCount 1).Trim()
            if ($running -gt $tested) {
                Write-Output "Note: Claude Code $running is newer than $tested, the newest Surl's hooks were tested with. $Hook passed its checks and keeps working."
            }
        }
        catch { } # No readable record of what was tested: nothing to compare with.
    }
    exit $code
}
catch {
    # Someone who has turned all our tools off does not need to hear that one is broken.
    if (Test-Path -LiteralPath $toolsOff -PathType Leaf -ErrorAction SilentlyContinue) { exit 0 }
    if ($failureFile) { Add-Failure }
    Write-HookMessage "$Hook is off line: $($_.Exception.Message)$(Get-Effect) Claude Code works as normal. To update it, run `"git pull --ff-only`" in the checkout; to turn it off, create the file $toolsOff, which turns off all our hooks."
    exit 0
}
