<#
.SYNOPSIS
    Checks that each Surl NuGet package has a .snupkg whose portable PDBs match the package's
    DLLs (ADR-0229, decision 3, Test A's machine-checkable half).

.DESCRIPTION
    Fails on the first check that fails, naming the check and the file, and exits 1; exits 0
    and prints one "ok" line per check per package when every check passes. Reads the
    packages with System.IO.Compression and System.Reflection.Metadata, both part of the
    runtime; nothing is installed, downloaded or run.

    For each package id (Surly.Surl.Api, Surly.Surl.Console, Surly.Surl.Mcp):

      1. symbol package present: <id>.<version>.snupkg exists beside <id>.<version>.nupkg.
      2. no pdb in nupkg: the .nupkg holds no .pdb file. This applies to the library package
         (Surly.Surl.Api) only: the SDK's tool pack deliberately keeps every PDB in the tool
         .nupkg as well as in the .snupkg (BL-2922), so for the two tool packages the check is
         reported as skipped.
      3. every Surl DLL has a PDB: each Surl DLL in the .nupkg (Surl.*.dll, surl.dll or
         surl-mcp.dll, under lib/net10.0/ for the Api package and tools/ for the two tools)
         has a .pdb at the same relative path in the .snupkg. There must be at least one.
      4. PDBs are portable: each of those PDBs starts with the BSJB signature, so none is a
         Windows (MSF) PDB.
      5. PDB id equals DLL id: the DLL's CodeView debug directory entry (GUID, age 1, stamp)
         equals the portable PDB's own id (GUID and stamp).

    -SelfTest runs the same checks over packages built in memory, including each negative
    case (missing .snupkg, missing PDB, swapped PDB, pdb inside the .nupkg, Windows PDB), and
    exits 0 only when every positive case passes and every negative case fails with its own
    message.

.PARAMETER PackageDirectory
    The directory holding the .nupkg and .snupkg files that dotnet pack wrote.

.PARAMETER Version
    The package version (the -p:Version value of the pack).

.PARAMETER PackageId
    The package ids to check. Defaults to the three Surl packages.

.PARAMETER SelfTest
    Run the checks over in-memory fixtures instead of real packages; needs no other parameter.

.EXAMPLE
    ./Test-NuGetSymbolPackages.ps1 -PackageDirectory nupkg -Version 0.0.0-test

.EXAMPLE
    ./Test-NuGetSymbolPackages.ps1 -SelfTest
#>
[CmdletBinding(DefaultParameterSetName = 'Packages')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Packages')] [string] $PackageDirectory,
    [Parameter(Mandatory, ParameterSetName = 'Packages')] [string] $Version,
    [Parameter(ParameterSetName = 'Packages')] [string[]] $PackageId = @('Surly.Surl.Api', 'Surly.Surl.Console', 'Surly.Surl.Mcp'),
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')] [switch] $SelfTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Where each package keeps its DLLs, and so where its PDBs sit in the .snupkg.
$DllRootByPackageId = @{
    'Surly.Surl.Api'     = 'lib/net10.0/'
    'Surly.Surl.Console' = 'tools/'
    'Surly.Surl.Mcp'     = 'tools/'
}

class SymbolCheckFailure : System.Exception {
    SymbolCheckFailure([string] $message) : base($message) {}
}

function Stop-Check {
    param([string] $Check, [string] $Message)
    throw [SymbolCheckFailure]::new("$Check`: $Message")
}

function Read-ZipEntryBytes {
    param([System.IO.Compression.ZipArchiveEntry] $Entry)
    $stream = $Entry.Open()
    try {
        $buffer = [System.IO.MemoryStream]::new()
        $stream.CopyTo($buffer)
        return , $buffer.ToArray()
    }
    finally { $stream.Dispose() }
}

function Test-IsSurlDllName {
    param([string] $FullName)
    $leaf = [System.IO.Path]::GetFileName($FullName)
    return ($leaf -like 'Surl.*.dll') -or ($leaf -eq 'surl.dll') -or ($leaf -eq 'surl-mcp.dll')
}

function Get-SurlDllEntries {
    param([System.IO.Compression.ZipArchive] $Archive, [string] $Root)
    return @($Archive.Entries | Where-Object {
            $_.FullName.StartsWith($Root, [System.StringComparison]::OrdinalIgnoreCase) -and (Test-IsSurlDllName $_.FullName)
        })
}

function Get-DllCodeViewId {
    param([byte[]] $DllBytes, [string] $Name)
    $reader = [System.Reflection.PortableExecutable.PEReader]::new([System.IO.MemoryStream]::new($DllBytes))
    try {
        foreach ($entry in $reader.ReadDebugDirectory()) {
            if ($entry.Type -eq [System.Reflection.PortableExecutable.DebugDirectoryEntryType]::CodeView) {
                $codeView = $reader.ReadCodeViewDebugDirectoryData($entry)
                return [pscustomobject]@{ Guid = $codeView.Guid; Age = $codeView.Age; Stamp = [uint32] $entry.Stamp }
            }
        }
    }
    finally { $reader.Dispose() }
    Stop-Check 'PDB id equals DLL id' "$Name has no CodeView debug directory entry."
}

function Get-PortablePdbId {
    param([byte[]] $PdbBytes)
    $provider = [System.Reflection.Metadata.MetadataReaderProvider]::FromPortablePdbStream([System.IO.MemoryStream]::new($PdbBytes))
    try {
        $id = [byte[]] @($provider.GetMetadataReader().DebugMetadataHeader.Id)
        return [pscustomobject]@{ Guid = [guid]::new([byte[]] $id[0..15]); Stamp = [System.BitConverter]::ToUInt32($id, 16) }
    }
    finally { $provider.Dispose() }
}

function Test-PdbIsPortable {
    param([byte[]] $PdbBytes)
    return $PdbBytes.Length -ge 4 -and $PdbBytes[0] -eq 0x42 -and $PdbBytes[1] -eq 0x53 -and $PdbBytes[2] -eq 0x4A -and $PdbBytes[3] -eq 0x42
}

# The checks 2 to 5 over one opened .nupkg and .snupkg; writes one ok line per check.
function Test-PackagePair {
    param(
        [string] $PackageId,
        [System.IO.Compression.ZipArchive] $Nupkg,
        [System.IO.Compression.ZipArchive] $Snupkg,
        [string] $DllRoot,
        [bool] $ToolPackage = $false
    )

    if ($ToolPackage) {
        Write-Host "skip $PackageId`: no pdb in nupkg (tool packages keep PDBs in the .nupkg)"
    }
        else {
        $pdbInNupkg = @($Nupkg.Entries | Where-Object { $_.FullName -like '*.pdb' })
        if ($pdbInNupkg.Count -gt 0) {
            Stop-Check 'no pdb in nupkg' "$PackageId's .nupkg holds $($pdbInNupkg.Count) .pdb file(s), first $($pdbInNupkg[0].FullName); PDBs belong in the .snupkg only."
        }
    Write-Host "ok   $PackageId`: no pdb in nupkg"
    }

    $dlls = @(Get-SurlDllEntries -Archive $Nupkg -Root $DllRoot)
    if ($dlls.Count -eq 0) {
        Stop-Check 'every Surl DLL has a PDB' "$PackageId's .nupkg holds no Surl DLL under $DllRoot."
    }
    $pdbPathOf = { param($dll) [System.IO.Path]::ChangeExtension($dll.FullName, '.pdb') }
    foreach ($dll in $dlls) {
        $pdbPath = & $pdbPathOf $dll
        if ($null -eq $Snupkg.GetEntry($pdbPath)) {
            Stop-Check 'every Surl DLL has a PDB' "$($dll.FullName) in $PackageId has no $pdbPath in the .snupkg."
        }
    }
    Write-Host "ok   $PackageId`: every Surl DLL has a PDB ($($dlls.Count) DLLs)"

    $pdbBytesByDll = @{}
    foreach ($dll in $dlls) {
        $pdbPath = & $pdbPathOf $dll
        $pdbBytes = Read-ZipEntryBytes $Snupkg.GetEntry($pdbPath)
        if (-not (Test-PdbIsPortable $pdbBytes)) {
            Stop-Check 'PDBs are portable' "$pdbPath for $($dll.FullName) in $PackageId is not a portable PDB (no BSJB signature); it is probably a Windows PDB."
        }
        $pdbBytesByDll[$dll.FullName] = $pdbBytes
    }
    Write-Host "ok   $PackageId`: PDBs are portable"

    foreach ($dll in $dlls) {
        $dllId = Get-DllCodeViewId -DllBytes (Read-ZipEntryBytes $dll) -Name $dll.FullName
        $pdbId = Get-PortablePdbId -PdbBytes $pdbBytesByDll[$dll.FullName]
        if ($dllId.Guid -ne $pdbId.Guid -or $dllId.Stamp -ne $pdbId.Stamp -or $dllId.Age -ne 1) {
            Stop-Check 'PDB id equals DLL id' ("$($dll.FullName) in $PackageId has CodeView id $($dllId.Guid) stamp $($dllId.Stamp) age $($dllId.Age) " +
                "but its PDB has id $($pdbId.Guid) stamp $($pdbId.Stamp).")
        }
    }
    Write-Host "ok   $PackageId`: PDB id equals DLL id ($($dlls.Count) pairs)"
}

# All five checks for one package id, from files in a directory.
function Test-PackageFiles {
    param([string] $Directory, [string] $PackageId, [string] $Version)

    $nupkgPath = Join-Path $Directory "$PackageId.$Version.nupkg"
    $snupkgPath = Join-Path $Directory "$PackageId.$Version.snupkg"
    if (-not (Test-Path -LiteralPath $nupkgPath)) {
        Stop-Check 'symbol package present' "$nupkgPath does not exist."
    }
    if (-not (Test-Path -LiteralPath $snupkgPath)) {
        Stop-Check 'symbol package present' "$PackageId $Version has no .snupkg: $snupkgPath does not exist."
    }
    Write-Host "ok   $PackageId`: symbol package present"

    $root = $DllRootByPackageId[$PackageId]
    if ($null -eq $root) { $root = 'tools/' }
    $nupkg = [System.IO.Compression.ZipFile]::OpenRead($nupkgPath)
    $snupkg = [System.IO.Compression.ZipFile]::OpenRead($snupkgPath)
    try { Test-PackagePair -PackageId $PackageId -Nupkg $nupkg -Snupkg $snupkg -DllRoot $root -ToolPackage ($root -eq 'tools/') }
    finally { $nupkg.Dispose(); $snupkg.Dispose() }
}

# ---- Self-test fixtures, built in memory ----

# A tiny managed DLL with a CodeView entry for its portable PDB; returns the DLL and PDB bytes.
function New-FixtureAssembly {
    param([string] $Name)
    $metadata = [System.Reflection.Metadata.Ecma335.MetadataBuilder]::new()
    $null = $metadata.AddModule(0, $metadata.GetOrAddString("$Name.dll"), $metadata.GetOrAddGuid([guid]::NewGuid()), [System.Reflection.Metadata.GuidHandle]::new(), [System.Reflection.Metadata.GuidHandle]::new())
    $null = $metadata.AddAssembly($metadata.GetOrAddString($Name), [version]::new(1, 0, 0, 0), [System.Reflection.Metadata.StringHandle]::new(), [System.Reflection.Metadata.BlobHandle]::new(), [System.Reflection.AssemblyFlags]0, [System.Reflection.AssemblyHashAlgorithm]0)
    $null = $metadata.AddTypeDefinition([System.Reflection.TypeAttributes]::NotPublic, [System.Reflection.Metadata.StringHandle]::new(), $metadata.GetOrAddString('<Module>'), [System.Reflection.Metadata.EntityHandle]::new(),
        [System.Reflection.Metadata.Ecma335.MetadataTokens]::FieldDefinitionHandle(1), [System.Reflection.Metadata.Ecma335.MetadataTokens]::MethodDefinitionHandle(1))

    $pdbBuilder = [System.Reflection.Metadata.Ecma335.PortablePdbBuilder]::new([System.Reflection.Metadata.Ecma335.MetadataBuilder]::new(), $metadata.GetRowCounts(), [System.Reflection.Metadata.MethodDefinitionHandle]::new(), $null)
    $pdbBlob = [System.Reflection.Metadata.BlobBuilder]::new()
    $contentId = $pdbBuilder.Serialize($pdbBlob)

    $debugDirectory = [System.Reflection.PortableExecutable.DebugDirectoryBuilder]::new()
    $debugDirectory.AddCodeViewEntry("$Name.pdb", $contentId, 0x0100)
    $peBuilder = [System.Reflection.PortableExecutable.ManagedPEBuilder]::new(
        [System.Reflection.PortableExecutable.PEHeaderBuilder]::CreateLibraryHeader(),
        [System.Reflection.Metadata.Ecma335.MetadataRootBuilder]::new($metadata),
        [System.Reflection.Metadata.BlobBuilder]::new(), $null, $null, $null, $debugDirectory, 0,
        [System.Reflection.Metadata.MethodDefinitionHandle]::new(), [System.Reflection.PortableExecutable.CorFlags]::ILOnly, $null)
    $peBlob = [System.Reflection.Metadata.BlobBuilder]::new()
    $null = $peBuilder.Serialize($peBlob)
    return [pscustomobject]@{ Dll = $peBlob.ToArray(); Pdb = $pdbBlob.ToArray() }
}

function New-FixtureArchive {
    param([hashtable] $FilesByPath)
    $memory = [System.IO.MemoryStream]::new()
    $writer = [System.IO.Compression.ZipArchive]::new($memory, [System.IO.Compression.ZipArchiveMode]::Create, $true)
    foreach ($path in $FilesByPath.Keys) {
        $entry = $writer.CreateEntry($path)
        $stream = $entry.Open()
        $stream.Write([byte[]] $FilesByPath[$path], 0, $FilesByPath[$path].Length)
        $stream.Dispose()
    }
    $writer.Dispose()
    $memory.Position = 0
    return [System.IO.Compression.ZipArchive]::new($memory, [System.IO.Compression.ZipArchiveMode]::Read)
}

# One check over fixtures: $Expect is $null for a pass, otherwise a text the failure must contain.
function Assert-SelfTestCase {
    param([string] $Name, [string] $Expect, [scriptblock] $Run)
    $failure = $null
    try { & $Run | Out-Null } catch [SymbolCheckFailure] { $failure = $_.Exception.Message }
    if ([string]::IsNullOrEmpty($Expect) -and $null -ne $failure) { throw "self-test '$Name' should pass but failed: $failure" }
    if (-not [string]::IsNullOrEmpty($Expect) -and $null -eq $failure) { throw "self-test '$Name' should fail with '$Expect' but passed." }
    if (-not [string]::IsNullOrEmpty($Expect) -and $failure -notlike "*$Expect*") { throw "self-test '$Name' should fail with '$Expect' but said: $failure" }
    Write-Host "ok   self-test: $Name"
}

function Invoke-SelfTest {
    $first = New-FixtureAssembly -Name 'Surl.First.UnitLibrary'
    $second = New-FixtureAssembly -Name 'Surl.Second.UnitLibrary'
    $other = New-FixtureAssembly -Name 'Newtonsoft.Other'
    $dllPath = 'lib/net10.0/Surl.First.UnitLibrary.dll'
    $pdbPath = 'lib/net10.0/Surl.First.UnitLibrary.pdb'
    $windowsPdb = [System.Text.Encoding]::ASCII.GetBytes('Microsoft C/C++ MSF 7.00' + ("`r`n" * 20))

    function Invoke-Pair {
        param([hashtable] $NupkgFiles, [hashtable] $SnupkgFiles)
        $nupkg = New-FixtureArchive $NupkgFiles
        $snupkg = New-FixtureArchive $SnupkgFiles
        try { Test-PackagePair -PackageId 'Surly.Surl.Api' -Nupkg $nupkg -Snupkg $snupkg -DllRoot 'lib/net10.0/' }
        finally { $nupkg.Dispose(); $snupkg.Dispose() }
    }

    Assert-SelfTestCase 'matching PDBs pass' $null {
        Invoke-Pair @{ $dllPath = $first.Dll; 'lib/net10.0/Surl.Second.UnitLibrary.dll' = $second.Dll; 'lib/net10.0/Other.dll' = $other.Dll } `
                    @{ $pdbPath = $first.Pdb; 'lib/net10.0/Surl.Second.UnitLibrary.pdb' = $second.Pdb }
    }
    Assert-SelfTestCase 'a non-Surl DLL without a PDB is ignored' $null {
        Invoke-Pair @{ $dllPath = $first.Dll; 'lib/net10.0/Other.dll' = $other.Dll } @{ $pdbPath = $first.Pdb }
    }
    Assert-SelfTestCase 'a PDB swapped for another DLL''s PDB' 'Surl.First.UnitLibrary.dll' {
        Invoke-Pair @{ $dllPath = $first.Dll } @{ $pdbPath = $second.Pdb }
    }
    Assert-SelfTestCase 'a missing PDB' 'has no lib/net10.0/Surl.First.UnitLibrary.pdb in the .snupkg' {
        Invoke-Pair @{ $dllPath = $first.Dll } @{ 'lib/net10.0/Unrelated.pdb' = $first.Pdb }
    }
    Assert-SelfTestCase 'a PDB inside the .nupkg' 'no pdb in nupkg' {
        Invoke-Pair @{ $dllPath = $first.Dll; $pdbPath = $first.Pdb } @{ $pdbPath = $first.Pdb }
    }
    Assert-SelfTestCase 'a tool package may keep PDBs in its .nupkg' $null {
        $nupkg = New-FixtureArchive @{ 'tools/net10.0/any/Surl.First.UnitLibrary.dll' = $first.Dll; 'tools/net10.0/any/Surl.First.UnitLibrary.pdb' = $first.Pdb }
        $snupkg = New-FixtureArchive @{ 'tools/net10.0/any/Surl.First.UnitLibrary.pdb' = $first.Pdb }
        try { Test-PackagePair -PackageId 'Surly.Surl.Mcp' -Nupkg $nupkg -Snupkg $snupkg -DllRoot 'tools/' -ToolPackage $true }
        finally { $nupkg.Dispose(); $snupkg.Dispose() }
    }
    Assert-SelfTestCase 'a Windows PDB' 'not a portable PDB' {
        Invoke-Pair @{ $dllPath = $first.Dll } @{ $pdbPath = $windowsPdb }
    }
    Assert-SelfTestCase 'a package with no Surl DLL' 'holds no Surl DLL' {
        Invoke-Pair @{ 'lib/net10.0/Other.dll' = $other.Dll } @{ 'lib/net10.0/Other.pdb' = $other.Pdb }
    }

    $directory = Join-Path ([System.IO.Path]::GetTempPath()) "surl-symbolpackages-selftest-$([guid]::NewGuid().ToString('N'))"
    $null = New-Item -ItemType Directory -Path $directory
    try {
        Assert-SelfTestCase 'a missing .nupkg' 'does not exist' {
            Test-PackageFiles -Directory $directory -PackageId 'Surly.Surl.Api' -Version '0.0.0-test'
        }
        [System.IO.File]::WriteAllBytes((Join-Path $directory 'Surly.Surl.Api.0.0.0-test.nupkg'), [byte[]] @(0))
        Assert-SelfTestCase 'a missing .snupkg' 'has no .snupkg' {
            Test-PackageFiles -Directory $directory -PackageId 'Surly.Surl.Api' -Version '0.0.0-test'
        }
    }
    finally { Remove-Item -LiteralPath $directory -Recurse -Force }
}

try {
    if ($SelfTest) {
        Invoke-SelfTest
        Write-Host 'SELF-TEST PASSED'
        exit 0
    }
    foreach ($id in $PackageId) {
        Test-PackageFiles -Directory $PackageDirectory -PackageId $id -Version $Version
    }
    Write-Host 'SYMBOL PACKAGES OK'
    exit 0
}
catch {
    Write-Host "FAIL $($_.Exception.Message)"
    exit 1
}
