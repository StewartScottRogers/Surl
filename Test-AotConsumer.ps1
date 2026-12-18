<#
.SYNOPSIS
    Publishes the Surl.Api native-AOT consumer from the packed Surly.Surl.Api package with warnings
    as errors, runs it and checks its native symbols (ADR-0229, decision 3; requirement NFR-021).

.DESCRIPTION
    Exits 0 when every step passes, printing one "ok" line per step, and exits 1 on the first step
    that fails, naming it ("FAIL Step N (name): why").

      1. package present   - PackageDirectory holds Surly.Surl.Api.<Version>.nupkg.
      2. feed prepared     - the consumer's local feed folder (Application/Surl.Api.AotConsumer/
                             packages-local) is emptied and filled with that one package, the
                             consumer's bin and obj are removed, and the global-packages folder's
                             surly.surl.api/<Version> is removed, so the restore must read this package.
      3. native publish    - dotnet publish -r <rid> -p:PublishAot=true -p:TreatWarningsAsErrors=true
                             -p:TrimmerSingleWarn=false exits 0, and its output holds no
                             "warning IL####", "warning NETSDK####", "warning NU####" and no
                             "ILC : ... warning" line (the filter is a second net: warnings are errors).
      4. it runs           - the executable exits 0 within 30 seconds and its first stdout line is
                             "AotConsumer ok".
      5. one native file   - no *.dll beside the executable, and its symbol file exists.
      6. native symbols    - Test-NativeSymbols.ps1 on the executable and its symbol file exits 0
                             (symbol identity match and disassembly).
      7. debugger session  - Test-NativeDebugSession.ps1 stops a batch gdb, lldb or cdb at the
                             "// debug-line" line of Program.cs. No debugger installed prints
                             "skipped" (never a pass); -RequireDebugger makes that a failure.

    The script writes only to the feed folder, the consumer's bin and obj, the global-packages
    folder's surly.surl.api/<Version> and a temporary publish directory it removes at the end.
    Pack first: dotnet pack Application/Surl.Api -c Release -p:Version=<v>
    -p:BundledProjectReferencesPrivateAssets=all -o <PackageDirectory>

.PARAMETER PackageDirectory
    The directory holding Surly.Surl.Api.<Version>.nupkg.

.PARAMETER Version
    The package version (the -p:Version given to dotnet pack).

.PARAMETER RuntimeIdentifier
    The runtime identifier to publish for, e.g. win-x64.

.PARAMETER RequireDebugger
    Makes a skipped debugger session (step 7) a failure.

.PARAMETER SelfTest
    Runs the publish-log filter and the output check over fixed fixtures and exits 0 or 1.

.EXAMPLE
    pwsh ./Test-AotConsumer.ps1 -PackageDirectory artifacts/pack -Version 0.0.0-consumer -RuntimeIdentifier win-x64

.EXAMPLE
    pwsh ./Test-AotConsumer.ps1 -SelfTest
#>
[CmdletBinding(DefaultParameterSetName = 'Check')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Check')] [string] $PackageDirectory,
    [Parameter(Mandatory, ParameterSetName = 'Check')] [string] $Version,
    [Parameter(Mandatory, ParameterSetName = 'Check')] [string] $RuntimeIdentifier,
    [Parameter(ParameterSetName = 'Check')] [switch] $RequireDebugger,
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')] [switch] $SelfTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepositoryRoot = $PSScriptRoot
$ConsumerDirectory = Join-Path $RepositoryRoot 'Application/Surl.Api.AotConsumer'
$FeedDirectory = Join-Path $ConsumerDirectory 'packages-local'
$ExecutableBaseName = 'AotConsumer'
$RunTimeoutSeconds = 30
$ExpectedFirstLine = 'AotConsumer ok'
$WarningPattern = 'warning\s+(IL\d{4}|NETSDK\d+|NU\d{4})'
$IlcWarningPattern = '^\s*ILC\s*:.*warning'

function Fail([string] $step, [string] $why) {
    throw "$step failed: $why"
}

function Write-Passed([string] $step, [string] $detail) {
    # Write-Host, not Write-Output: a step function's output is its return value.
    Write-Host "ok   $step - $detail"
}

# --- The two checks that need no machine: the warning filter and the run-output check ---------

# The lines of a publish log that are an AOT, trim, SDK or NuGet warning (or an ILC warning).
function Get-PublishWarningLines([string[]] $logLines) {
    @($logLines | Where-Object { $_ -match $WarningPattern -or $_ -match $IlcWarningPattern })
}

# $null when the consumer's output is right, otherwise what is wrong with it.
function Get-RunOutputProblem([int] $exitCode, [string] $stdout) {
    if ($exitCode -ne 0) { return "it exited $exitCode, not 0." }
    $firstLine = ($stdout -split "`r?`n")[0]
    if ($firstLine -cne $ExpectedFirstLine) { return "its first line is '$firstLine', not '$ExpectedFirstLine'." }
    return $null
}

function Invoke-SelfTest {
    $clean = @(
        'Determining projects to restore...',
        '  Restored Z:\x\AotConsumer.csproj (in 2 sec).',
        '  Generating native code',
        '  AotConsumer -> Z:\x\bin\Release\net10.0\win-x64\publish\')
    $il3050 = $clean + 'Z:\a\Foo.cs(10,5): warning IL3050: Using member requires dynamic code [Z:\x\AotConsumer.csproj]'
    $il2026 = $clean + 'ILLink : Trim analysis warning IL2026: Surl.Foo.Bar(): Using member ''X'' which has ''RequiresUnreferencedCodeAttribute'' (see Surl.Foo.dll) warning IL2026 [Z:\x\AotConsumer.csproj]'
    $nu1603 = $clean + 'Z:\x\AotConsumer.csproj : warning NU1603: AotConsumer depends on Surly.Surl.Api (>= 1.0.0) but it was not found.'
    $ilc = $clean + 'ILC : Native compilation warning: something only ILCompiler reports'
    $failures = [System.Collections.Generic.List[string]]::new()
    $expectations = @(
        @{ Name = 'clean log is quiet'; Lines = $clean; Count = 0 },
        @{ Name = 'IL3050 fires'; Lines = $il3050; Count = 1 },
        @{ Name = 'IL2026 from an assembly fires'; Lines = $il2026; Count = 1 },
        @{ Name = 'NU1603 fires'; Lines = $nu1603; Count = 1 },
        @{ Name = 'ILC warning line fires'; Lines = $ilc; Count = 1 })
    foreach ($expectation in $expectations) {
        $found = @(Get-PublishWarningLines $expectation.Lines).Count
        if ($found -ne $expectation.Count) { $failures.Add("filter '$($expectation.Name)': found $found line(s), expected $($expectation.Count).") }
        else { Write-Output "ok   filter: $($expectation.Name)" }
    }
    $outputCases = @(
        @{ Name = 'exit 0 and AotConsumer ok'; Code = 0; Out = "AotConsumer ok`n"; Problem = $false },
        @{ Name = 'exit 1 is a problem'; Code = 1; Out = "AotConsumer ok`n"; Problem = $true },
        @{ Name = 'wrong first line is a problem'; Code = 0; Out = "hello`n"; Problem = $true },
        @{ Name = 'empty output is a problem'; Code = 0; Out = ''; Problem = $true })
    foreach ($case in $outputCases) {
        $problem = Get-RunOutputProblem $case.Code $case.Out
        if (($null -ne $problem) -ne $case.Problem) { $failures.Add("run output '$($case.Name)': got '$problem'.") }
        else { Write-Output "ok   run output: $($case.Name)" }
    }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Output "FAIL $_" }
        exit 1
    }
    Write-Output 'self-test passed.'
    exit 0
}

# --- The steps ------------------------------------------------------------------------------

function Test-PackagePresent {
    $step = 'Step 1 (package present)'
    $package = Join-Path $PackageDirectory "Surly.Surl.Api.$Version.nupkg"
    if (-not (Test-Path -LiteralPath $package -PathType Leaf)) {
        Fail $step "'$PackageDirectory' holds no Surly.Surl.Api.$Version.nupkg."
    }
    Write-Passed $step $package
    return $package
}

function Initialize-Feed([string] $package) {
    $step = 'Step 2 (feed prepared)'
    if (Test-Path -LiteralPath $FeedDirectory) { Remove-Item -LiteralPath $FeedDirectory -Recurse -Force }
    New-Item -ItemType Directory -Path $FeedDirectory | Out-Null
    Copy-Item -LiteralPath $package -Destination $FeedDirectory
    foreach ($folder in 'bin', 'obj') {
        $path = Join-Path $ConsumerDirectory $folder
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
    }
    $packagesRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages' }
    $cached = Join-Path $packagesRoot "surly.surl.api/$Version"
    if (Test-Path -LiteralPath $cached) { Remove-Item -LiteralPath $cached -Recurse -Force }
    Write-Passed $step "feed holds only $(Split-Path $package -Leaf); no cached surly.surl.api/$Version"
}

function Invoke-NativePublish([string] $outputDirectory) {
    $step = 'Step 3 (native publish)'
    $arguments = @('publish', $ConsumerDirectory, '-c', 'Release', '-r', $RuntimeIdentifier,
        "-p:SurlApiVersion=$Version", '-p:PublishAot=true', '-p:TreatWarningsAsErrors=true',
        '-p:TrimmerSingleWarn=false', '-o', $outputDirectory)
    $log = @(& dotnet @arguments 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) {
        $tail = ($log | Select-Object -Last 15) -join [Environment]::NewLine
        Fail $step "dotnet publish exited $exitCode. Last lines:$([Environment]::NewLine)$tail"
    }
    $warnings = @(Get-PublishWarningLines $log)
    if ($warnings.Count -gt 0) {
        Fail $step "the publish output holds $($warnings.Count) warning line(s):$([Environment]::NewLine)$($warnings -join [Environment]::NewLine)"
    }
    Write-Passed $step "published for $RuntimeIdentifier with 0 warnings"
}

function Get-ExecutableName {
    if ($RuntimeIdentifier -like 'win-*') { "$ExecutableBaseName.exe" } else { $ExecutableBaseName }
}

function Test-ExecutableRuns([string] $executable) {
    $step = 'Step 4 (it runs)'
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new($executable)
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($startInfo)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($RunTimeoutSeconds * 1000)) {
        $process.Kill($true)
        Fail $step "the consumer did not exit within $RunTimeoutSeconds seconds."
    }
    $process.WaitForExit()
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    $problem = Get-RunOutputProblem $process.ExitCode $stdout
    if ($problem) { Fail $step "$problem stderr: $stderr" }
    Write-Passed $step $ExpectedFirstLine
}

function Get-SymbolFilePath([string] $outputDirectory) {
    if ($RuntimeIdentifier -like 'win-*') { return Join-Path $outputDirectory "$ExecutableBaseName.pdb" }
    if ($RuntimeIdentifier -like 'osx-*') { return Join-Path $outputDirectory "$ExecutableBaseName.dSYM" }
    return Join-Path $outputDirectory "$ExecutableBaseName.dbg"
}

function Test-OneNativeFile([string] $outputDirectory) {
    $step = 'Step 5 (one native file)'
    $libraries = @(Get-ChildItem -LiteralPath $outputDirectory -Filter '*.dll')
    if ($libraries.Count -gt 0) { Fail $step "the publish directory holds $($libraries.Name -join ', ')." }
    $symbols = Get-SymbolFilePath $outputDirectory
    if (-not (Test-Path -LiteralPath $symbols)) { Fail $step "the symbol file '$symbols' does not exist." }
    Write-Passed $step "no *.dll; symbol file $(Split-Path $symbols -Leaf)"
    return $symbols
}

function Test-NativeSymbolsOfConsumer([string] $executable, [string] $symbols) {
    $step = 'Step 6 (native symbols)'
    # dumpbin is found through vswhere, which Visual Studio keeps in this folder on Windows.
    if ($IsWindows) {
        $installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer'
        if ((Test-Path -LiteralPath $installer) -and ($env:PATH -notlike "*$installer*")) {
            $env:PATH = "$installer$([System.IO.Path]::PathSeparator)$env:PATH"
        }
    }
    $script = Join-Path $RepositoryRoot 'Test-NativeSymbols.ps1'
    $log = @(& (Join-Path $PSHOME 'pwsh') -NoProfile -File $script -Binary $executable -SymbolFile $symbols 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        Fail $step "Test-NativeSymbols.ps1 exited $LASTEXITCODE.$([Environment]::NewLine)$($log -join [Environment]::NewLine)"
    }
    Write-Passed $step ($log | Select-Object -Last 1)
}

# Test-NativeDebugSession.ps1: a batch gdb, lldb or cdb session that stops at the consumer's
# "// debug-line" line. Exit 2 from it is a skip, printed as "skipped", never counted as a pass;
# -RequireDebugger makes it a failure.
function Test-DebuggerSession([string] $executable, [string] $symbols) {
    $step = 'Step 7 (debugger session)'
    $script = Join-Path $RepositoryRoot 'Test-NativeDebugSession.ps1'
    $sourceFile = Join-Path $ConsumerDirectory 'Program.cs'
    $sessionArguments = @('-NoProfile', '-File', $script, '-Binary', $executable, '-SymbolFile', $symbols, '-SourceFile', $sourceFile)
    if ($RequireDebugger) { $sessionArguments += '-RequireDebugger' }
    $log = @(& (Join-Path $PSHOME 'pwsh') @sessionArguments 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    if ($exitCode -eq 2) {
        Write-Host "skipped $step - $($log | Select-Object -Last 1)"
        return 'skipped'
    }
    if ($exitCode -ne 0) {
        Fail $step "Test-NativeDebugSession.ps1 exited $exitCode.$([Environment]::NewLine)$($log -join [Environment]::NewLine)"
    }
    Write-Host ($log -join [Environment]::NewLine)
    Write-Passed $step ($log | Select-Object -Last 1)
    return 'ran'
}

try {
    if ($SelfTest) { Invoke-SelfTest }

    $package = Test-PackagePresent
    Initialize-Feed $package
    $outputDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "aot-consumer-$([guid]::NewGuid().ToString('n'))"
    try {
        Invoke-NativePublish $outputDirectory
        $executable = Join-Path $outputDirectory (Get-ExecutableName)
        Test-ExecutableRuns $executable
        $symbols = Test-OneNativeFile $outputDirectory
        Test-NativeSymbolsOfConsumer $executable $symbols
        $debuggerSession = Test-DebuggerSession $executable $symbols
    } finally {
        if (Test-Path -LiteralPath $outputDirectory) { Remove-Item -LiteralPath $outputDirectory -Recurse -Force -ErrorAction SilentlyContinue }
    }
    if ($debuggerSession -eq 'skipped') { Write-Output 'aot consumer ok (debugger session skipped: no debugger installed)' }
    else { Write-Output 'aot consumer ok' }
    exit 0
} catch {
    Write-Output "FAIL $($_.Exception.Message)"
    exit 1
}
