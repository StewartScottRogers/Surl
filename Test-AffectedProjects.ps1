<#
.SYNOPSIS
    Runs the fast tests of only the test projects affected by the changes between two git
    refs, or the whole fast suite when Get-AffectedProjects.ps1 says it is required.

.DESCRIPTION
    The confirm step of the short-lock integration (ADR-0202): after a rebase onto a moved
    origin/factory/phase-1 a lane builds the whole solution, then runs this script with the
    commit it verified as -From. It asks Get-AffectedProjects.ps1 which projects the range
    changed or reaches through ProjectReference, keeps the *.UnitTests projects, and runs
    `dotnet test --no-build --filter "TestCategory!=Integration"` on each. Build the
    solution first: the script never builds.

    Prints one Passed!/Failed! line per test project, then a summary line, "TESTS PASSED" or
    "TESTS FAILED", and exits 0 or 1. An affected set with no test project is a pass: the
    status line says what was (not) run.

.PARAMETER From
    The base git ref (the commit already verified).

.PARAMETER To
    The new git ref. Defaults to HEAD.

.EXAMPLE
    powershell -NoProfile -File Test-AffectedProjects.ps1 -From <verified-base-sha>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$From,
    [string]$To = 'HEAD'
)

$ErrorActionPreference = 'Stop'
$filter = 'TestCategory!=Integration'

# Linux and macOS have PowerShell only as pwsh: use it there.
$shell = if ($env:OS -eq 'Windows_NT') { 'powershell' } else { 'pwsh' }
$output = @(& $shell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Get-AffectedProjects.ps1') -From $From -To $To)
if ($LASTEXITCODE -ne 0) { Write-Output 'TESTS FAILED: Get-AffectedProjects.ps1 failed'; exit 1 }

$statusLine = @($output | Where-Object { $_ -like '# *' })
$statusLine | ForEach-Object { Write-Output $_ }
$projects = @($output | Where-Object { $_ -notlike '# *' -and $_ -ne '' })
$fullSuiteRequired = @($statusLine | Where-Object { $_ -like '# FULL SUITE REQUIRED*' }).Count -gt 0

$failed = 0
$ran = 0
if ($fullSuiteRequired) {
    $lines = @(& dotnet test (Join-Path $PSScriptRoot 'Surl.slnx') --no-build --filter $filter 2>&1)
    $lines | Where-Object { $_ -match '^\s*(Passed|Failed)!' -or $_ -match 'error' } | ForEach-Object { Write-Output $_ }
    $ran = @($lines | Where-Object { $_ -match '^\s*(Passed|Failed)!' }).Count
    $failed = @($lines | Where-Object { $_ -match '^\s*Failed!' }).Count
    if ($LASTEXITCODE -ne 0 -and $failed -eq 0) { $failed = 1 }
}
else {
    $testProjects = @($projects | Where-Object { $_ -like '*.UnitTests.csproj' })
    foreach ($project in $testProjects) {
        $lines = @(& dotnet test (Join-Path $PSScriptRoot $project) --no-build --filter $filter 2>&1)
        $summary = @($lines | Where-Object { $_ -match '^\s*(Passed|Failed)!' })
        if ($summary.Count -eq 0) {
            Write-Output "Failed!  $project : no test summary line"
            $lines | Select-Object -Last 15 | ForEach-Object { Write-Output $_ }
            $failed++
        }
        else {
            $summary | ForEach-Object { Write-Output "$($_.Trim()) [$project]" }
            if ($LASTEXITCODE -ne 0) { $failed++ }
        }
        $ran++
    }
}

if ($failed -gt 0) { Write-Output "TESTS FAILED: $failed of $ran test run(s) failed"; exit 1 }
Write-Output "TESTS PASSED: $ran test project(s) run$(if ($fullSuiteRequired) { ' (full suite)' })"
exit 0
