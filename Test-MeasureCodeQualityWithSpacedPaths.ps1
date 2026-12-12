<#
.SYNOPSIS
    Proves Measure-CodeQuality.ps1 works when every path it is given contains a space, and
    that it creates nothing in the checkout outside those paths.

.DESCRIPTION
    Makes a temporary folder whose name contains a space, runs Measure-CodeQuality.ps1 for one
    small library with -ResultsDirectory, -ReportPath and -JsonPath all inside it (and TEMP
    pointing into it, so the default-path code sees a space too), then checks that:
      * Measure-CodeQuality.ps1 exited 0,
      * the report and the JSON file exist where they were asked for, and
      * the checkout gained no untracked entry (git status --porcelain --untracked-files=all,
        compared before and after).
    Exits 0 only when all three hold; otherwise prints what failed and exits 1.

.PARAMETER Library
    The production library to measure. Defaults to a small one.
#>
[CmdletBinding()]
param(
    [string] $Library = 'Surl.Cryptography.Poly1305.UnitLibrary'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = $PSScriptRoot
$measureScript = Join-Path $repositoryRoot 'Measure-CodeQuality.ps1'

function Get-UntrackedEntries {
    # Each entry is one line of porcelain output; --untracked-files=all lists every file.
    # Only "?? path" lines: edits to tracked files (the person's own work) are not the script's doing.
    return @(git -C $repositoryRoot status --porcelain --untracked-files=all | Where-Object { $_ -like '?? *' } | Sort-Object)
}

$spacedRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("Surl Spaced Paths " + [guid]::NewGuid().ToString('N').Substring(0, 8))
$resultsDirectory = Join-Path $spacedRoot 'results dir'
$reportPath = Join-Path $spacedRoot 'quality report.md'
$jsonPath = Join-Path $spacedRoot 'quality data.json'
$spacedTemp = Join-Path $spacedRoot 'temp dir'
New-Item -ItemType Directory -Path $spacedTemp -Force | Out-Null

$before = Get-UntrackedEntries
$failures = New-Object System.Collections.Generic.List[string]
$previousTemp = $env:TEMP
$previousTmp = $env:TMP
try {
    $env:TEMP = $spacedTemp
    $env:TMP = $spacedTemp
    # A child process, so the script's own exit does not end this check and TEMP is the spaced one.
    # Two names in one comma list, as a caller of `powershell -File` writes them (BL-2852): the
    # script must split it itself, because -File delivers it as the single string "a,b".
    $libraryList = "$Library,Surl.NoSuchLibrary.UnitLibrary"
    $arguments = @('-NoProfile', '-File', $measureScript, '-Library', $libraryList,
        '-ResultsDirectory', $resultsDirectory, '-ReportPath', $reportPath, '-JsonPath', $jsonPath)
    & powershell @arguments | Out-Host
    $exitCode = $LASTEXITCODE
}
finally {
    $env:TEMP = $previousTemp
    $env:TMP = $previousTmp
}

if ($exitCode -ne 0) { $failures.Add("Measure-CodeQuality.ps1 exited $exitCode.") }
if (-not (Test-Path -LiteralPath $reportPath)) { $failures.Add("No report at '$reportPath'.") }
if (-not (Test-Path -LiteralPath $jsonPath)) { $failures.Add("No JSON at '$jsonPath'.") }

# Second case: a caller in cmd that leaves a spaced path unquoted. The shell splits it, and the
# unfixed script bound the stray second half to -ResultsDirectory, a path relative to the checkout
# (the folder "Rogers"). It must now refuse to run (non-zero) and create nothing.
$unquotedPath = Join-Path $spacedRoot 'unquoted.json'
$splitCommand = "powershell -NoProfile -File `"$measureScript`" -Library $Library -JsonPath $unquotedPath"
Push-Location $repositoryRoot
try {
    cmd /c "$splitCommand 2>&1" | Out-Host
    $splitExitCode = $LASTEXITCODE
}
finally {
    Pop-Location
}
if ($splitExitCode -eq 0) { $failures.Add('An unquoted spaced -JsonPath was accepted; it must be refused.') }

$after = Get-UntrackedEntries
$gained = @($after | Where-Object { $_ -notin $before })
foreach ($entry in $gained) { $failures.Add("The checkout gained: $entry") }

Remove-Item -LiteralPath $spacedRoot -Recurse -Force -ErrorAction SilentlyContinue

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "FAIL: $_" -ForegroundColor Red }
    exit 1
}
Write-Host 'PASS: Measure-CodeQuality.ps1 handled spaced paths and left the checkout alone.' -ForegroundColor Green
exit 0
