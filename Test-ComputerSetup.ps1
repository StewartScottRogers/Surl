<#
.SYNOPSIS
    Reports what this computer lacks for working on Surl, and the step that supplies each
    thing (ADR-0231, decision 6). See Documentation/Wiki/New-Computer.md.

.DESCRIPTION
    It only reads: it downloads, installs, signs in and changes nothing. It prints one line
    per thing, "ok" or "MISSING", under four groups, and under each MISSING line the remedy:

      1. Required to build and test: git, a GIT_DIR that does not point elsewhere, and a .NET
         SDK that satisfies global.json (dotnet itself is asked).
      2. Needed to publish native AOT: what the linker needs.
      3. Needed to record upstream curl and run the local conformance tests: each build in
         UpstreamCurlBuilds.json for this operating system and architecture, by path and
         SHA-256.
      4. Needed to work the board, merge and release: gh and its sign-in, the git name and
         email, and Claude Code.

    Only group 1 decides the exit code: 0 when nothing in it is missing, 1 when something is.
    With -All every group counts.

    The output holds presence, versions and the pinned paths only - no token, name, email
    address or user profile path - so it can be pasted in public. Asking gh whether it is
    signed in contacts GitHub; nothing else here uses the network.

    It runs in Windows PowerShell 5.1 and in PowerShell 7, and finds the repository from its
    own location.

.PARAMETER All
    Exit 1 when anything in any group is missing, not only in group 1.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-ComputerSetup.ps1
#>
[CmdletBinding()]
param(
    [switch] $All
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = $PSScriptRoot
$onWindows = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT
$onMacOS = -not $onWindows -and (Test-Path -LiteralPath '/System/Library/CoreServices/SystemVersion.plist')

if ($onWindows) {
    $processor = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
    $architecture = if ($processor -eq 'ARM64') { 'arm64' } else { 'x64' }
    $platform = "win-$architecture"
}
else {
    $processor = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    $architecture = if ($processor -eq 'Arm64') { 'arm64' } else { 'x64' }
    $platform = $(if ($onMacOS) { 'osx' } else { 'linux' }) + "-$architecture"
}

$script:missingRequired = 0
$script:missingOptional = 0
$script:inRequiredGroup = $true

function Write-Group([string] $title, [bool] $required) {
    $script:inRequiredGroup = $required
    Write-Host ''
    Write-Host $title
}

function Write-Present([string] $what) {
    Write-Host "  ok       $what"
}

function Write-Missing([string] $what, [string] $remedy) {
    if ($script:inRequiredGroup) { $script:missingRequired++ } else { $script:missingOptional++ }
    Write-Host "  MISSING  $what"
    Write-Host "           -> $remedy"
}

function Find-Program([string] $name) {
    Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
}

# Runs a program and returns its exit code and lines. A native program writing to stderr must
# not stop the script, which is what 'Stop' would make Windows PowerShell 5.1 do.
function Invoke-ReadOnlyProgram($program, [string[]] $arguments) {
    $ErrorActionPreference = 'Continue'
    try {
        $lines = @(& $program.Source @arguments 2>&1 | ForEach-Object { "$_" })
        return New-Object psobject -Property @{ ExitCode = $LASTEXITCODE; Lines = $lines }
    }
    catch {
        return New-Object psobject -Property @{ ExitCode = -1; Lines = @() }
    }
}

# The first version number a program prints for --version, or $null when it cannot be run.
function Get-ProgramVersion($program) {
    $result = Invoke-ReadOnlyProgram $program @('--version')
    if ($result.ExitCode -ne 0) { return $null }
    foreach ($line in $result.Lines) {
        if ($line -match '\d+\.\d+\.\d+[0-9A-Za-z.\-]*') { return $Matches[0] }
    }
    return $null
}

# SHA-256 through .NET: Get-FileHash does not load in a Windows PowerShell started from PowerShell 7.
function Get-Sha256([string] $path) {
    $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $sha256 = [Security.Cryptography.SHA256]::Create()
        return [BitConverter]::ToString($sha256.ComputeHash($stream)).Replace('-', '')
    }
    finally {
        $stream.Dispose()
    }
}

function Get-JsonValue($object, [string] $name) {
    $property = $object.PSObject.Properties[$name]
    if ($property) { return $property.Value }
    return $null
}

# --- 1. Required to build and test ---------------------------------------------------------

function Test-GitAndGitDirectory {
    $git = Find-Program 'git'
    $version = if ($git) { Get-ProgramVersion $git }
    if ($version) {
        Write-Present "git $version"
    }
    else {
        $remedy = if ($onWindows) { 'winget install -e --id Git.Git, then open a new terminal' } else { 'install git with the system package manager' }
        Write-Missing 'git' $remedy
    }

    if (-not $env:GIT_DIR) {
        Write-Present 'GIT_DIR is not set'
        return
    }

    $named = $env:GIT_DIR
    $own = $null
    if ($git) {
        Remove-Item env:GIT_DIR
        try {
            $result = Invoke-ReadOnlyProgram $git @('-C', $repositoryRoot, 'rev-parse', '--absolute-git-dir')
            if ($result.ExitCode -eq 0 -and $result.Lines.Count -gt 0) { $own = $result.Lines[0] }
        }
        finally {
            $env:GIT_DIR = $named
        }
    }
    $namesThisCheckout = $false
    if ($own) {
        $full = [IO.Path]::GetFullPath([IO.Path]::Combine((Get-Location).ProviderPath, $named))
        $namesThisCheckout = $full.TrimEnd('\', '/') -eq [IO.Path]::GetFullPath($own).TrimEnd('\', '/')
    }
    if ($namesThisCheckout) {
        Write-Present 'GIT_DIR names this checkout'
    }
    else {
        Write-Missing 'GIT_DIR is set to something other than this checkout, so git commands here fail or act elsewhere' 'Remove-Item env:GIT_DIR, or start again from a new terminal; if it comes back, delete the GIT_DIR environment variable'
    }
}

function Test-DotNetSdk {
    $globalJson = Join-Path $repositoryRoot 'global.json'
    if (-not (Test-Path -LiteralPath $globalJson)) {
        Write-Missing 'global.json beside this script' 'run the script from a clone of the Surl repository'
        return
    }
    $sdk = (Get-Content -LiteralPath $globalJson -Raw | ConvertFrom-Json).sdk
    $wanted = "$($sdk.version), rollForward $($sdk.rollForward)"
    $major = $sdk.version.Split('.')[0]

    $version = $null
    $dotnet = Find-Program 'dotnet'
    if ($dotnet) {
        # dotnet applies the global.json of the folder it runs in.
        Push-Location -LiteralPath $repositoryRoot
        try { $version = Get-ProgramVersion $dotnet } finally { Pop-Location }
    }
    if ($version) {
        Write-Present ".NET SDK $version (global.json asks for $wanted)"
        return
    }
    $remedy = if ($onWindows) { "winget install -e --id Microsoft.DotNet.SDK.$major, then open a new terminal" }
    else { "install the .NET $major SDK: https://dotnet.microsoft.com/download" }
    Write-Missing ".NET SDK satisfying global.json ($wanted)" $remedy
}

# --- 2. Publish native AOT -----------------------------------------------------------------

function Test-NativeAotOnWindows {
    $programFiles = ${env:ProgramFiles(x86)}
    $installer = Join-Path $programFiles 'Microsoft Visual Studio\Installer'
    $vswhere = Join-Path $installer 'vswhere.exe'
    $component = if ($architecture -eq 'arm64') { 'Microsoft.VisualStudio.Component.VC.Tools.ARM64' } else { 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64' }
    $installBuildTools = 'winget install -e --id Microsoft.VisualStudio.2022.BuildTools --override "--passive --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended' +
        $(if ($architecture -eq 'arm64') { " --add $component" }) + '" (or add "Desktop development with C++" in the Visual Studio Installer)'

    $toolsVersion = $null
    if (Test-Path -LiteralPath $vswhere) {
        Write-Present "vswhere in $installer"
        $onPath = @($env:PATH -split ';' | Where-Object { $_.Trim('"').TrimEnd('\') -eq $installer }).Count -gt 0
        if ($onPath) {
            Write-Present 'the Visual Studio Installer folder is on PATH'
        }
        else {
            Write-Missing 'the Visual Studio Installer folder on PATH' "before dotnet publish: `$env:PATH += ';$installer'"
        }
        $application = New-Object psobject -Property @{ Source = $vswhere }
        $result = Invoke-ReadOnlyProgram $application @('-latest', '-products', '*', '-requires', $component, '-property', 'installationVersion')
        if ($result.ExitCode -eq 0 -and $result.Lines.Count -gt 0) { $toolsVersion = $result.Lines[0] }
    }
    else {
        Write-Missing "vswhere in $installer" $installBuildTools
    }

    if ($toolsVersion) {
        Write-Present "C++ build tools for $architecture (Visual Studio $toolsVersion)"
    }
    else {
        Write-Missing "C++ build tools (linker) for $architecture" $installBuildTools
    }

    $libraries = Join-Path $programFiles "Windows Kits\10\Lib\*\um\$architecture\kernel32.lib"
    $kernel32 = @(Get-Item -Path $libraries -ErrorAction SilentlyContinue)
    if ($kernel32.Count -gt 0) {
        $newest = $kernel32 | ForEach-Object { $_.Directory.Parent.Parent.Name } | Sort-Object | Select-Object -Last 1
        Write-Present "Windows SDK libraries $newest"
    }
    else {
        Write-Missing "Windows SDK libraries for $architecture" $installBuildTools
    }
}

function Test-NativeAotOnLinuxOrMacOS {
    if ($onMacOS) {
        $remedy = 'xcode-select --install'
    }
    else {
        $remedy = 'sudo apt-get install -y clang zlib1g-dev (or the same packages of this distribution)'
    }
    $clang = Find-Program 'clang'
    $version = if ($clang) { Get-ProgramVersion $clang }
    if ($version) { Write-Present "clang $version" } else { Write-Missing 'clang' $remedy }
    if (-not $onMacOS) {
        if (Test-Path -LiteralPath '/usr/include/zlib.h') { Write-Present 'zlib headers' } else { Write-Missing 'zlib headers' $remedy }
    }
}

# --- 3. Record upstream curl and run the local conformance tests ----------------------------

# Where the repository says each pinned build comes from, read from the pin's own origin.
function Get-BuildSource($build) {
    $origin = "$(Get-JsonValue $build 'origin')"
    $path = Get-JsonValue $build 'defaultPath'
    if ($origin -match '^Git for Windows') {
        return 'copy mingw64/ from Git-2.55.0.5-64-bit.tar.bz2 of git-for-windows release v2.55.0.windows.5 to C:\Program Files\Git\mingw64 (Git 2.56 and later delete it; Documentation/Wiki/Running-The-Repository.md)'
    }
    if ($origin -match 'Built from source by (\S+\.ps1)') {
        $buildScript = $Matches[1]
        return "build it with ./$buildScript -OutputPath $path (needs Docker; it downloads sources)"
    }
    if ($origin -match 'stunnel/static-curl' -and $origin -match '(curl-[A-Za-z0-9_\-.]+?\.tar\.xz)') {
        return "extract curl from https://github.com/stunnel/static-curl/releases/download/8.21.0/$($Matches[1]) to $path"
    }
    if ($origin -match 'curl-for-win' -and $origin -match '(curl-([0-9._]+)-win64-mingw\.zip)') {
        return "unpack https://curl.se/windows/dl-$($Matches[2])/$($Matches[1]) into C:\UpstreamCurl (ADR-0017)"
    }
    return 'the repository records no download for this build; see UpstreamCurlBuilds.json'
}

function Test-PinnedFile([string] $path, [string] $sha256, [string] $what, [string] $source) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        Write-Missing "$what - absent: $path" $source
        return
    }
    try {
        $actual = Get-Sha256 $path
    }
    catch {
        Write-Missing "$what - cannot be read: $path" 'check that this account may read the file'
        return
    }
    if ($actual -eq $sha256) {
        Write-Present "$what at $path"
    }
    else {
        Write-Missing "$what - wrong file (its SHA-256 is not the pinned one): $path" $source
    }
}

function Test-UpstreamCurlBuilds {
    $manifest = Join-Path $repositoryRoot 'UpstreamCurlBuilds.json'
    if (-not (Test-Path -LiteralPath $manifest)) {
        Write-Missing 'UpstreamCurlBuilds.json beside this script' 'run the script from a clone of the Surl repository'
        return
    }
    $builds = @((Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).builds | Where-Object { $_.platform -eq $platform })
    if ($builds.Count -eq 0) {
        Write-Missing "a pinned upstream curl build for $platform" 'UpstreamCurlBuilds.json pins none; pinning one is a decision recorded in an ADR (ADR-0003)'
        return
    }
    $before = $script:missingOptional + $script:missingRequired
    foreach ($build in $builds) {
        $role = Get-JsonValue $build 'role'
        if (-not $role) { $role = 'reference' }
        $kind = Get-JsonValue $build 'kind'
        if (-not $kind) { $kind = 'curl' }
        $release = if ("$(Get-JsonValue $build 'version')" -match '(?:curl|libcurl/)\s?(\d+\.\d+\.\d+)') { " $($Matches[1])" }
        $what = "$role $kind$release"
        $source = Get-BuildSource $build

        $programs = Get-JsonValue $build 'programs'
        if ($programs) {
            foreach ($program in $programs.PSObject.Properties) {
                Test-PinnedFile (Join-Path $build.defaultPath $program.Name) $program.Value "$what program $($program.Name)" $source
            }
        }
        else {
            Test-PinnedFile $build.defaultPath $build.sha256 $what $source
        }
    }
    if (($script:missingOptional + $script:missingRequired) -gt $before) {
        Write-Host '  note     Downloading a pinned build needs Stewart''s approval first (ADR-0003). This script downloads nothing.'
    }

    if ($platform -eq 'linux-x64') {
        if (Find-Program 'kinit') { Write-Present 'kinit, for the GSSAPI conformance test' }
        else { Write-Missing 'kinit, for the GSSAPI conformance test' 'sudo apt-get install -y --no-install-recommends krb5-user (ADR-0078)' }
    }
}

# --- 4. Work the board, merge and release ---------------------------------------------------

function Test-GitHubCli {
    $gh = Find-Program 'gh'
    $version = if ($gh) { Get-ProgramVersion $gh }
    $remedy = if ($onWindows) { 'winget install -e --id GitHub.cli, then open a new terminal' } else { 'install gh: https://cli.github.com' }
    if (-not $version) {
        Write-Missing 'gh (GitHub CLI)' $remedy
        Write-Missing 'gh signed in to github.com' 'install gh, then: gh auth login'
        return
    }
    Write-Present "gh $version"
    # Only the exit code is used: what gh prints names the account.
    $status = Invoke-ReadOnlyProgram $gh @('auth', 'status', '--hostname', 'github.com')
    if ($status.ExitCode -eq 0) { Write-Present 'gh signed in to github.com' }
    else { Write-Missing 'gh signed in to github.com (or GitHub cannot be reached)' 'gh auth login' }
}

function Test-GitIdentity {
    $git = Find-Program 'git'
    foreach ($setting in 'user.name', 'user.email') {
        $value = $null
        if ($git) {
            $named = $env:GIT_DIR
            if ($named) { Remove-Item env:GIT_DIR }
            try {
                $result = Invoke-ReadOnlyProgram $git @('-C', $repositoryRoot, 'config', '--get', $setting)
                if ($result.ExitCode -eq 0) { $value = ($result.Lines -join '').Trim() }
            }
            finally {
                if ($named) { $env:GIT_DIR = $named }
            }
        }
        if ($value) { Write-Present "git $setting is set" }
        else { Write-Missing "git $setting" "git config --global $setting `"<your $($setting.Split('.')[1])>`"" }
    }
}

function Test-ClaudeCode {
    $claude = Find-Program 'claude'
    $version = if ($claude) { Get-ProgramVersion $claude }
    if ($version) {
        Write-Present "Claude Code $version (whether it is signed in is not checked)"
        return
    }
    $remedy = if ($onWindows) { 'winget install -e --id Anthropic.ClaudeCode, then run claude once to sign in' }
    else { 'curl -fsSL https://claude.ai/install.sh | bash, then run claude once to sign in' }
    Write-Missing 'Claude Code' $remedy
}

# --------------------------------------------------------------------------------------------

Write-Host "Surl computer setup check ($platform, PowerShell $($PSVersionTable.PSVersion))"

Write-Group 'Required to build and test (decides the exit code)' $true
Test-GitAndGitDirectory
Test-DotNetSdk

Write-Group 'Needed to publish native AOT' $false
if ($onWindows) { Test-NativeAotOnWindows } else { Test-NativeAotOnLinuxOrMacOS }

Write-Group 'Needed to record upstream curl and run the local conformance tests' $false
Test-UpstreamCurlBuilds

Write-Group 'Needed to work the board, merge and release' $false
Test-GitHubCli
Test-GitIdentity
Test-ClaudeCode

Write-Host ''
Write-Host "$($script:missingRequired) missing of what building and testing requires; $($script:missingOptional) missing of the rest."
if ($script:missingRequired -gt 0 -or ($All -and $script:missingOptional -gt 0)) { exit 1 }
exit 0
