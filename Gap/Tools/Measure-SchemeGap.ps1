<#
.SYNOPSIS
    Measures which of pinned upstream curl's URL schemes a built surl listens for, and writes
    this platform's entry of Gap/Measurements/protocols.json (ADR-0243, the protocols area).

.DESCRIPTION
    The schemes are the union of the protocols fields of the curl-kind builds in
    UpstreamCurlBuilds.json, the same list on every platform. A scheme in
    scheme-exclusions.json is excluded with its reason and is not tried. For each other scheme
    surl is started on <scheme>://127.0.0.1:0, with --self-signed for the schemes that are TLS
    from the first byte and --throwaway-hostkey for scp and sftp, and stopped by its own
    process ID. A start that is still running after the timeout with no listening line is tried once
    more, so that a slow first start of a freshly built surl is not measured as a gap.

        match       surl wrote its "Listening on" line for the scheme.
        gap         surl exited, or wrote no such line in time in either of two starts; exitCode
                    (null when it was still running) and message (its stderr) are kept.
        unmeasured  surl could not be started.
        excluded    no server answers the scheme.

    A match says surl listens for the scheme. It is not proof of how it behaves.

    It builds nothing and runs no curl. Entries of other platforms in the output file are kept.

.PARAMETER SurlPath
    The built surl executable, for example the one in the folder of
    "dotnet build Application/Surl.Console -o <folder>".

.PARAMETER Commit
    The commit surl was built from. Default: HEAD of this checkout.

.PARAMETER Platform
    The platform name. Default: the one this runs on, such as win-x64.

.PARAMETER OutputPath
    Default: Gap/Measurements/protocols.json.

.EXAMPLE
    pwsh -NoProfile -File Gap/Tools/Measure-SchemeGap.ps1 -SurlPath <folder>/surl.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SurlPath,
    [string]$Commit,
    [string]$Platform,
    [string]$OutputPath,
    [string]$BuildsPath,
    [string]$ExclusionsPath,
    [int]$TimeoutSeconds = 30
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $OutputPath) { $OutputPath = Join-Path $repositoryRoot 'Gap/Measurements/protocols.json' }
if (-not $BuildsPath) { $BuildsPath = Join-Path $repositoryRoot 'UpstreamCurlBuilds.json' }
if (-not $ExclusionsPath) { $ExclusionsPath = Join-Path $repositoryRoot 'Gap/Baselines/scheme-exclusions.json' }

# What a scheme needs before surl will listen: a certificate for the schemes that are TLS from
# the first byte, a host key for SSH.
$SchemeOptions = @{}
foreach ($scheme in 'ftps', 'gophers', 'https', 'imaps', 'ldaps', 'mqtts', 'pop3s', 'smbs', 'smtps', 'wss') { $SchemeOptions[$scheme] = '--self-signed' }
foreach ($scheme in 'scp', 'sftp') { $SchemeOptions[$scheme] = '--throwaway-hostkey' }

function Resolve-FullPath([string]$Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

function Read-Json([string]$Path) {
    return [System.IO.File]::ReadAllText((Resolve-FullPath $Path), [System.Text.Encoding]::UTF8) | ConvertFrom-Json
}

function Get-RunningPlatform {
    $runtime = [System.Runtime.InteropServices.RuntimeInformation]
    $system = if ($runtime::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)) { 'win' }
    elseif ($runtime::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::OSX)) { 'osx' }
    else { 'linux' }
    return "$system-$($runtime::OSArchitecture.ToString().ToLowerInvariant())"
}

function Read-CurlSchemes([string]$Path) {
    $schemes = New-Object 'System.Collections.Generic.SortedSet[string]' ([System.StringComparer]::Ordinal)
    foreach ($build in (Read-Json $Path).builds) {
        if ($build.PSObject.Properties['kind'] -and $build.kind -ne 'curl') { continue }
        foreach ($scheme in $build.protocols.Split(' ', [System.StringSplitOptions]::RemoveEmptyEntries)) { [void]$schemes.Add($scheme) }
    }
    if ($schemes.Count -eq 0) { throw "$Path names no protocols for any curl build." }
    return $schemes
}

function New-Item-Result([string]$Scheme, [string]$State, [string]$Reason) {
    return [ordered]@{ item = $Scheme; state = $State; reason = $Reason }
}

# Starts surl once for one scheme, reads stdout until the listening line, the end or the deadline.
function Measure-SchemeStart([string]$Scheme, [string]$Executable) {
    $arguments = "$Scheme`://127.0.0.1:0"
    if ($SchemeOptions.ContainsKey($Scheme)) { $arguments = "$($SchemeOptions[$Scheme]) $arguments" }
    $start = New-Object System.Diagnostics.ProcessStartInfo($Executable, $arguments)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.WorkingDirectory = [System.IO.Path]::GetTempPath()
    try { $process = [System.Diagnostics.Process]::Start($start) }
    catch { return New-Item-Result $Scheme 'unmeasured' "surl could not be started: $($_.Exception.Message)" }

    $listening = "^Listening on $([regex]::Escape($Scheme))://127\.0\.0\.1:\d+/$"
    $errorText = $process.StandardError.ReadToEndAsync()
    $deadline = [System.Diagnostics.Stopwatch]::StartNew()
    $matched = $false
    $ended = $false
    try {
        while (-not $matched -and -not $ended) {
            $line = $process.StandardOutput.ReadLineAsync()
            $remaining = [int][Math]::Max(0, $TimeoutSeconds * 1000 - $deadline.ElapsedMilliseconds)
            if (-not $line.Wait($remaining)) { break }
            if ($null -eq $line.Result) { $ended = $true }
            elseif ($line.Result -match $listening) { $matched = $true }
        }
        if ($matched) { return New-Item-Result $Scheme 'match' "surl reported listening for surl $arguments" }

        $exited = $ended -and $process.WaitForExit($TimeoutSeconds * 1000)
        if (-not $exited) { $process.Kill(); $process.WaitForExit() }
        $result = New-Item-Result $Scheme 'gap' $(if ($exited) { "surl $arguments exited without reporting that it listens." } else { "surl $arguments reported no listening line within $TimeoutSeconds s." })
        $result['exitCode'] = if ($exited) { $process.ExitCode } else { $null }
        $result['message'] = $errorText.Result.Replace("`r`n", "`n").Trim()
        return $result
    }
    finally {
        if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
}

# A start that timed out is tried once more: the first start of freshly built files can be slow.
# A surl that exited has given its answer and is not started again.
function Measure-Scheme([string]$Scheme, [string]$Executable) {
    $result = Measure-SchemeStart $Scheme $Executable
    if ($result['state'] -ne 'gap' -or $null -ne $result['exitCode']) { return $result }

    $result = Measure-SchemeStart $Scheme $Executable
    if ($result['state'] -eq 'gap' -and $null -eq $result['exitCode']) { $result['reason'] += ' It was started twice.' }
    return $result
}

# pwsh reads a yyyy-MM-dd string of JSON as a date; this writes it back as it was.
function ConvertTo-DateText($Value) {
    if ($Value -is [DateTime]) { return $Value.ToString('yyyy-MM-dd', [System.Globalization.CultureInfo]::InvariantCulture) }
    return [string]$Value
}

$executable = Resolve-FullPath $SurlPath
if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) { throw "There is no surl at $executable." }
if (-not $Platform) { $Platform = Get-RunningPlatform }
if (-not $Commit) {
    $Commit = [string](git -C $repositoryRoot rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) { throw 'git rev-parse HEAD failed; give -Commit.' }
}

$exclusions = @{}
foreach ($exclusion in (Read-Json $ExclusionsPath).exclusions) {
    if (-not $exclusion.reason) { throw "The exclusion of $($exclusion.scheme) states no reason." }
    $exclusions[$exclusion.scheme] = $exclusion.reason
}

$items = @(foreach ($scheme in (Read-CurlSchemes $BuildsPath)) {
        if ($exclusions.ContainsKey($scheme)) { $result = New-Item-Result $scheme 'excluded' $exclusions[$scheme] }
        else { $result = Measure-Scheme $scheme $executable }
        Write-Host "$($result['state'].PadRight(10)) $scheme"
        $result
    })

$platforms = [ordered]@{}
$fullOutputPath = Resolve-FullPath $OutputPath
if (Test-Path -LiteralPath $fullOutputPath -PathType Leaf) {
    foreach ($property in (Read-Json $fullOutputPath).platforms.PSObject.Properties) {
        $property.Value.date = ConvertTo-DateText $property.Value.date
        $platforms[$property.Name] = $property.Value
    }
}
$platforms[$Platform] = [ordered]@{
    commit = $Commit
    date   = [DateTime]::UtcNow.ToString('yyyy-MM-dd', [System.Globalization.CultureInfo]::InvariantCulture)
    items  = $items
}

$json = [ordered]@{ platforms = $platforms } | ConvertTo-Json -Depth 6
[void][System.IO.Directory]::CreateDirectory((Split-Path -Parent $fullOutputPath))
[System.IO.File]::WriteAllText($fullOutputPath, $json.Replace("`r`n", "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Output "Wrote $fullOutputPath"
