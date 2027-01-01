<#
.SYNOPSIS
    Prints the projects affected by the changes between two git refs: every project that
    holds a changed file plus every project that references one of those, directly or
    transitively (the reverse ProjectReference closure).

.DESCRIPTION
    A lane that has only changed a little can build and test only the affected test
    projects instead of the whole fast suite (Documentation/Planning/Project-Split-Plan.md,
    section 2.1 N1 and A1).

    Output: one repository-relative csproj path per line, with forward slashes, sorted, on
    standard output. Status lines start with "# " and say whether the full suite is
    required and why; callers keep the lines that do not start with "# ". When the full
    suite is required, every project in the repository is printed.

    The full suite is required when a solution-wide file changed (Directory.Build.props,
    Directory.Build.targets, Directory.Packages.props, global.json, Surl.slnx,
    MSTestSettings.cs, TimedTestThreadPoolReserve.cs, CodeMetricsConfig.txt, .editorconfig,
    any *.props or *.targets) or
    when anything in Surl.Protocol.Abstractions changed.

    A changed file belongs to the project whose folder is its nearest ancestor folder
    holding a *.csproj. Files with no such folder (documents, tasks, scripts) affect no
    project. ProjectReference items are read from the csproj files in the working tree, so
    check out -To (or work on it) before running. The script is plain PowerShell and runs
    under Windows PowerShell 5.1 and pwsh.

.PARAMETER Project
    Closure mode (Measure-CodeQuality.ps1 -Library): instead of reading a git diff, treat
    the projects whose name (csproj file name without extension) matches any of these
    wildcard patterns as the changed ones and print them plus every project that references
    them, directly or transitively. The full-suite rules do not apply in this mode.

.PARAMETER From
    The base git ref (the commit already verified).

.PARAMETER To
    The new git ref. Defaults to HEAD.

.EXAMPLE
    powershell -NoProfile -File Get-AffectedProjects.ps1 -From origin/factory/phase-1 -To HEAD
#>
[CmdletBinding(DefaultParameterSetName = 'Diff')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Diff')][string]$From,
    [Parameter(ParameterSetName = 'Diff')][string]$To = 'HEAD',
    [Parameter(Mandatory = $true, ParameterSetName = 'Closure')][string[]]$Project
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = (& git -C $PSScriptRoot rev-parse --show-toplevel).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Not inside a git repository.' }
$rootPrefix = [System.IO.Path]::GetFullPath($repositoryRoot).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar

function ConvertTo-RelativePath([string]$fullPath) {
    $full = [System.IO.Path]::GetFullPath($fullPath)
    $relative = $full.Substring($rootPrefix.Length)
    return $relative.Replace('\', '/')
}

$changedPaths = @()
if ($PSCmdlet.ParameterSetName -eq 'Diff') {
    $changedPaths = @(& git -C $repositoryRoot diff --name-only --no-renames "$From" "$To" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "git diff failed: $($changedPaths -join ' ')" }
    $changedPaths = @($changedPaths | Where-Object { $_ -ne '' })
}

# Every project in the repository (skip build output and worktree copies).
$projectFiles = @(Get-ChildItem -LiteralPath $repositoryRoot -Recurse -Filter '*.csproj' -File |
    Where-Object { $_.FullName.Substring($rootPrefix.Length) -notmatch '(^|[\\/])(bin|obj|\.claude|\.vs|data)[\\/]' })

$projectByRelativePath = @{}
$projectFolders = @{}
foreach ($file in $projectFiles) {
    $relative = ConvertTo-RelativePath $file.FullName
    $projectByRelativePath[$relative.ToLowerInvariant()] = $relative
    $projectFolders[(Split-Path $relative -Parent).Replace('\', '/').ToLowerInvariant()] = $relative
}
$allProjects = @($projectByRelativePath.Values | Sort-Object { $_ } )

# Reverse edges: referenced project -> projects that reference it.
$referencedBy = @{}
foreach ($file in $projectFiles) {
    $relative = ConvertTo-RelativePath $file.FullName
    [xml]$xml = Get-Content -LiteralPath $file.FullName -Raw
    foreach ($reference in @($xml.SelectNodes('//ProjectReference'))) {
        $include = $reference.GetAttribute('Include')
        if ([string]::IsNullOrEmpty($include)) { continue }
        $target = ConvertTo-RelativePath (Join-Path $file.DirectoryName $include.Replace('\', [System.IO.Path]::DirectorySeparatorChar))
        $key = $target.ToLowerInvariant()
        if (-not $referencedBy.ContainsKey($key)) { $referencedBy[$key] = New-Object System.Collections.Generic.List[string] }
        $referencedBy[$key].Add($relative)
    }
}

$solutionWideNames = @('Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props',
    'global.json', 'Surl.slnx', 'MSTestSettings.cs', 'TimedTestThreadPoolReserve.cs', 'CodeMetricsConfig.txt', '.editorconfig')

$fullSuiteReasons = New-Object System.Collections.Generic.List[string]
$changedProjects = New-Object System.Collections.Generic.HashSet[string]

if ($PSCmdlet.ParameterSetName -eq 'Closure') {
    foreach ($relative in $allProjects) {
        $projectName = [System.IO.Path]::GetFileNameWithoutExtension($relative)
        if (@($Project | Where-Object { $projectName -like $_ }).Count -gt 0) { [void]$changedProjects.Add($relative) }
    }
}

foreach ($path in $changedPaths) {
    $leaf = [System.IO.Path]::GetFileName($path)
    if ($solutionWideNames -contains $leaf -or $leaf -like '*.props' -or $leaf -like '*.targets') {
        $fullSuiteReasons.Add("solution-wide file changed: $path")
        continue
    }
    # Walk up to the nearest folder that holds a csproj.
    $folder = (Split-Path $path -Parent).Replace('\', '/').ToLowerInvariant()
    while ($true) {
        if ($projectFolders.ContainsKey($folder)) {
            [void]$changedProjects.Add($projectFolders[$folder])
            if ($folder.EndsWith('surl.protocol.abstractions.unitlibrary')) {
                $fullSuiteReasons.Add("Surl.Protocol.Abstractions changed: $path")
            }
            break
        }
        if ([string]::IsNullOrEmpty($folder)) { break }
        $parent = Split-Path $folder -Parent
        $folder = if ($null -eq $parent) { '' } else { $parent.Replace('\', '/') }
    }
}

if ($fullSuiteReasons.Count -gt 0) {
    Write-Output "# FULL SUITE REQUIRED: $($fullSuiteReasons[0])$(if ($fullSuiteReasons.Count -gt 1) { " (and $($fullSuiteReasons.Count - 1) more)" })"
    $allProjects
    return
}

$affected = New-Object System.Collections.Generic.HashSet[string]
$pending = New-Object System.Collections.Generic.Queue[string]
foreach ($project in $changedProjects) { if ($affected.Add($project)) { $pending.Enqueue($project) } }
while ($pending.Count -gt 0) {
    $current = $pending.Dequeue()
    $key = $current.ToLowerInvariant()
    if (-not $referencedBy.ContainsKey($key)) { continue }
    foreach ($dependent in $referencedBy[$key]) {
        if ($affected.Add($dependent)) { $pending.Enqueue($dependent) }
    }
}

Write-Output "# Full suite not required: $($changedProjects.Count) changed project(s), $($affected.Count) affected of $($allProjects.Count)."
$affected | Sort-Object
