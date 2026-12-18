<#
.SYNOPSIS
    Checks that a native-AOT executable's symbol file is the one built with it, and that its machine
    code can be disassembled (ADR-0229, decision 3; requirement NFR-021, native half of Test B).

.DESCRIPTION
    Exits 0 when every check passes, printing one "ok" line per check, and exits 1 on the first
    check that fails, naming it ("FAIL <check>: <why>").

    Windows (BL-2928). The executable is a PE file and its symbol file a Microsoft C/C++ MSF 7.00
    ".pdb" - a different format from the portable PDBs of the managed packages, which
    Test-NuGetSymbolPackages.ps1 checks.
      1. PE has a CodeView entry     - the PE debug directory holds an RSDS record (GUID, age, path).
      2. PDB is MSF 7.00             - the symbol file starts with the MSF 7.00 signature and its
                                       stream directory reads cleanly (a short file is truncated).
      3. GUID equal                  - the GUID in the PDB info stream (stream 1) equals the PE's.
      4. age equal                   - the age equals the PE's. A PDB age greater than the image's is
                                       legitimate only for an incrementally linked image, which a
                                       release publish never is, so it is required equal.
      5. disassembly produced        - dumpbin /disasm:nobytes /section:.text prints, in its first
                                       200 lines, at least ten instruction lines and one function
                                       label. dumpbin comes from the Visual Studio install vswhere
                                       finds; without it the script fails with "dumpbin not found".

    Linux and macOS are BL-2929's: Get-NativeSymbolsPlatform names the platform and
    Invoke-NativeSymbolChecks dispatches on it, so BL-2929 adds its functions and one switch arm
    beside the Windows ones, and its parser fixtures to Invoke-SelfTest.

.PARAMETER Binary
    The native executable (surl.exe on Windows).

.PARAMETER SymbolFile
    Its symbol file. Defaults to the binary's name with the .pdb extension, beside the binary.

.PARAMETER SelfTest
    Runs the PE CodeView and MSF parsers over bytes built in memory (valid, truncated and
    mismatching) and exits 0 or 1. Needs neither a binary nor Visual Studio.

.PARAMETER SkipDisassembly
    Only with -SelfTest: skips the live dumpbin run the self-test makes when dumpbin is present.
    A real check never skips disassembly.

.EXAMPLE
    pwsh ./Test-NativeSymbols.ps1 -Binary publish\surl.exe -SymbolFile publish\surl.pdb

.EXAMPLE
    pwsh ./Test-NativeSymbols.ps1 -SelfTest
#>
[CmdletBinding(DefaultParameterSetName = 'Check')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Check')] [string] $Binary,
    [Parameter(ParameterSetName = 'Check')] [string] $SymbolFile,
    [Parameter(Mandatory, ParameterSetName = 'SelfTest')] [switch] $SelfTest,
    [Parameter(ParameterSetName = 'SelfTest')] [switch] $SkipDisassembly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$MsfSignature = [byte[]]([System.Text.Encoding]::ASCII.GetBytes("Microsoft C/C++ MSF 7.00`r`n") + [byte[]](0x1A, 0x44, 0x53, 0, 0, 0))
$PdbInfoStreamIndex = 1
$PdbInfoStreamHeaderLength = 28   # version, signature, age (3 x uint32), then the 16-byte GUID
$NilStreamSize = [uint32]::MaxValue
$DisassemblyLinesRead = 200
$DisassemblyInstructionsRequired = 10
$DisassemblyTimeoutSeconds = 120

function Fail([string] $check, [string] $why) {
    throw "$check`: $why"
}

function Write-Passed([string] $check) {
    Write-Output "ok   $check"
}

# --- Platform seam (BL-2929 adds 'linux' and 'macos' behaviour here) -------------------------------

function Get-NativeSymbolsPlatform {
    if ($IsWindows) { 'windows' } elseif ($IsLinux) { 'linux' } elseif ($IsMacOS) { 'macos' } else { 'unknown' }
}

function Invoke-NativeSymbolChecks([string] $binaryPath, [string] $symbolPath) {
    $platform = Get-NativeSymbolsPlatform
    switch ($platform) {
        'windows' { Invoke-WindowsNativeSymbolChecks $binaryPath $symbolPath }
        default   { Fail 'platform' "no native symbol check for '$platform' yet (BL-2929 adds Linux and macOS)." }
    }
}

# --- Windows: PE CodeView entry --------------------------------------------------------------------

# Returns Guid, Age and PdbPath from the PE's RSDS record, or throws a message starting
# 'not a PE file' or 'no CodeView entry'.
function Read-PeCodeViewId([System.IO.Stream] $stream) {
    $reader = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        try {
            $null = $reader.PEHeaders
            $entries = $reader.ReadDebugDirectory()
        } catch [System.BadImageFormatException] {
            throw "not a PE file ($($_.Exception.Message))"
        }
        return Select-CodeViewId $reader $entries
    } finally { $reader.Dispose() }
}

function Get-PeCodeViewId([string] $path) {
    $stream = [System.IO.File]::OpenRead($path)
    try { return Read-PeCodeViewId $stream } finally { $stream.Dispose() }
}

function Get-PeCodeViewIdFromBytes([byte[]] $bytes) {
    return Read-PeCodeViewId ([System.IO.MemoryStream]::new($bytes))
}

function Select-CodeViewId($reader, $entries) {
    foreach ($entry in $entries) {
        if ($entry.Type -eq [System.Reflection.PortableExecutable.DebugDirectoryEntryType]::CodeView) {
            $data = $reader.ReadCodeViewDebugDirectoryData($entry)
            return [pscustomobject]@{ Guid = $data.Guid; Age = [int]$data.Age; PdbPath = $data.Path }
        }
    }
    throw 'no CodeView entry in the PE debug directory'
}

# --- Windows: MSF 7.00 symbol file -----------------------------------------------------------------

function Read-ExactBytes([System.IO.Stream] $stream, [long] $offset, [int] $count, [string] $what) {
    if ($offset -lt 0 -or ($offset + $count) -gt $stream.Length) {
        throw "truncated MSF file: $what at offset $offset ($count bytes) lies beyond the file's $($stream.Length) bytes"
    }
    $null = $stream.Seek($offset, [System.IO.SeekOrigin]::Begin)
    $buffer = [byte[]]::new($count)
    $done = 0
    while ($done -lt $count) {
        $read = $stream.Read($buffer, $done, $count - $done)
        if ($read -le 0) { throw "truncated MSF file: could not read $what" }
        $done += $read
    }
    return , $buffer
}

function Get-BlockCount([uint64] $byteCount, [uint32] $blockSize) {
    return [int][math]::Ceiling([double]$byteCount / [double]$blockSize)
}

# Reads the MSF superblock and stream directory, then the first 28 bytes of stream 1 (the PDB info
# stream). Returns Guid, Age, Version, StreamCount and BlockSize. Throws 'not an MSF 7.00 file' for a
# file with another signature and 'truncated MSF file' for one that ends early.
function Read-MsfPdbId([System.IO.Stream] $stream) {
    $superblock = Read-ExactBytes $stream 0 56 'the superblock'
    for ($i = 0; $i -lt $MsfSignature.Length; $i++) {
        if ($superblock[$i] -ne $MsfSignature[$i]) { throw 'not an MSF 7.00 file (signature "Microsoft C/C++ MSF 7.00" missing)' }
    }
    $blockSize = [BitConverter]::ToUInt32($superblock, 32)
    $blockCount = [BitConverter]::ToUInt32($superblock, 40)
    $directoryBytes = [BitConverter]::ToUInt32($superblock, 44)
    $blockMapBlock = [BitConverter]::ToUInt32($superblock, 52)
    if ($blockSize -lt 512 -or $blockSize -gt 65536 -or ($blockSize -band ($blockSize - 1)) -ne 0) {
        throw "not an MSF 7.00 file (block size $blockSize is not a power of two from 512 to 65536)"
    }
    if ($stream.Length -lt ([uint64]$blockCount * $blockSize)) {
        throw "truncated MSF file: the superblock says $blockCount blocks of $blockSize bytes ($([uint64]$blockCount * $blockSize) bytes) but the file has $($stream.Length)"
    }
    if ($directoryBytes -lt 8 -or $directoryBytes -gt 268435456) {
        throw "not an MSF 7.00 file (stream directory length $directoryBytes is not plausible)"
    }

    $directoryBlocks = Get-BlockCount $directoryBytes $blockSize
    $map = Read-ExactBytes $stream ([long]$blockMapBlock * $blockSize) (4 * $directoryBlocks) 'the stream directory block map'
    $directory = [byte[]]::new($directoryBlocks * $blockSize)
    for ($b = 0; $b -lt $directoryBlocks; $b++) {
        $block = Read-ExactBytes $stream ([long][BitConverter]::ToUInt32($map, 4 * $b) * $blockSize) $blockSize "directory block $b"
        [Array]::Copy($block, 0, $directory, [long]$b * $blockSize, $blockSize)
    }

    $streamCount = [BitConverter]::ToUInt32($directory, 0)
    if ($streamCount -le $PdbInfoStreamIndex -or (4 + 4 * [uint64]$streamCount) -gt $directoryBytes) {
        throw "truncated MSF file: the directory names $streamCount streams, too few for the PDB info stream"
    }
    $sizes = foreach ($s in 0..$PdbInfoStreamIndex) {
        $raw = [BitConverter]::ToUInt32($directory, 4 + 4 * $s)
        if ($raw -eq $NilStreamSize) { [uint32]0 } else { $raw }
    }
    $infoSize = $sizes[$PdbInfoStreamIndex]
    if ($infoSize -lt $PdbInfoStreamHeaderLength) {
        throw "truncated MSF file: the PDB info stream holds $infoSize bytes, fewer than the $PdbInfoStreamHeaderLength its header needs"
    }
    # Block lists follow the size table, stream after stream; stream 1's follows stream 0's.
    $firstBlockIndex = 4 + 4 * [int]$streamCount + 4 * (Get-BlockCount $sizes[0] $blockSize)
    $info = [byte[]]::new($PdbInfoStreamHeaderLength)
    $copied = 0
    $infoBlocks = Get-BlockCount $infoSize $blockSize
    for ($b = 0; $b -lt $infoBlocks -and $copied -lt $PdbInfoStreamHeaderLength; $b++) {
        $entry = $firstBlockIndex + 4 * $b
        if ($entry + 4 -gt $directoryBytes) { throw 'truncated MSF file: the directory ends inside the PDB info stream block list' }
        $block = Read-ExactBytes $stream ([long][BitConverter]::ToUInt32($directory, $entry) * $blockSize) $blockSize "PDB info stream block $b"
        $take = [math]::Min($blockSize, $PdbInfoStreamHeaderLength - $copied)
        [Array]::Copy($block, 0, $info, $copied, $take)
        $copied += $take
    }
    return [pscustomobject]@{
        Version     = [BitConverter]::ToUInt32($info, 0)
        Age         = [int][BitConverter]::ToUInt32($info, 8)
        Guid        = [Guid]::new([byte[]]$info[12..27])
        StreamCount = $streamCount
        BlockSize   = $blockSize
    }
}

# --- Windows: disassembly --------------------------------------------------------------------------

function Find-Dumpbin {
    $vswhere = $null
    $onPath = Get-Command vswhere -ErrorAction SilentlyContinue
    if ($onPath) { $vswhere = $onPath.Source }
    if (-not $vswhere) {
        $installer = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (Test-Path $installer) { $vswhere = $installer }
    }
    if (-not $vswhere) { Fail 'dumpbin' 'dumpbin not found: vswhere.exe is neither on PATH nor in the Visual Studio Installer folder.' }
    # -requires keeps vswhere off installs that carry no C++ tools (SQL Server Management Studio is one).
    $found = & $vswhere -latest -products '*' -requires 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64' -find '**\Hostx64\x64\dumpbin.exe' | Select-Object -First 1
    if (-not $found) { Fail 'dumpbin' 'dumpbin not found: the Visual Studio install vswhere finds has no dumpbin.exe.' }
    return $found
}

# Counts, in the lines dumpbin /disasm printed, instruction lines ("  0000000140001000: sub rsp,28h")
# and function labels (a line in column 0 ending in ':' that is not a header line).
function Measure-Disassembly([string[]] $lines) {
    $instructions = 0
    $labels = 0
    foreach ($line in $lines) {
        if ($line -match '^\s+[0-9A-Fa-f]{8,16}:\s+(?:[0-9A-Fa-f]{2}\s)*\s*[a-z][a-z0-9]*(\s|$)') { $instructions++ }
        elseif ($line -match '^\S[^\s:]*:$' -and $line -notmatch '^(Dump of|Section contents|File Type)') { $labels++ }
    }
    return [pscustomobject]@{ Instructions = $instructions; Labels = $labels }
}

function Read-DumpbinDisassembly([string] $dumpbin, [string] $binaryPath, [int] $lineCount) {
    $info = [System.Diagnostics.ProcessStartInfo]::new($dumpbin)
    foreach ($argument in '/nologo', '/disasm:nobytes', '/section:.text', $binaryPath) { $info.ArgumentList.Add($argument) }
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.UseShellExecute = $false
    $process = [System.Diagnostics.Process]::Start($info)
    try {
        $lines = [System.Collections.Generic.List[string]]::new()
        $deadline = [DateTime]::UtcNow.AddSeconds($DisassemblyTimeoutSeconds)
        while ($lines.Count -lt $lineCount -and [DateTime]::UtcNow -lt $deadline) {
            $line = $process.StandardOutput.ReadLine()
            if ($null -eq $line) { break }
            $lines.Add($line)
        }
        return , $lines.ToArray()
    } finally {
        # Only the 200 lines are wanted; dumpbin would otherwise print the whole 39 MB .text. Kills this process alone.
        if (-not $process.HasExited) { $process.Kill($true) }
        $process.Dispose()
    }
}

function Test-Disassembly([string] $binaryPath) {
    $check = 'disassembly produced'
    $dumpbin = Find-Dumpbin
    $lines = Read-DumpbinDisassembly $dumpbin $binaryPath $DisassemblyLinesRead
    $found = Measure-Disassembly $lines
    if ($found.Instructions -lt $DisassemblyInstructionsRequired) {
        Fail $check "dumpbin /disasm printed $($found.Instructions) instruction lines in its first $($lines.Count) lines, fewer than $DisassemblyInstructionsRequired."
    }
    if ($found.Labels -lt 1) {
        Fail $check "dumpbin /disasm printed no function label in its first $($lines.Count) lines (is the .pdb beside the binary?)."
    }
    Write-Passed "$check - $($found.Instructions) instruction lines and $($found.Labels) function label(s) in the first $($lines.Count) lines"
}

# --- Windows: the checks in order ------------------------------------------------------------------

function Test-GuidAndAge($peId, $pdbId) {
    if ($peId.Guid -ne $pdbId.Guid) {
        Fail 'GUID equal' "GUID mismatch: the executable's CodeView GUID is $($peId.Guid) but the symbol file's is $($pdbId.Guid); this .pdb was not built with this binary."
    }
    Write-Passed "GUID equal - $($peId.Guid)"
    if ($peId.Age -ne $pdbId.Age) {
        Fail 'age equal' "age mismatch: the executable's CodeView age is $($peId.Age) but the symbol file's is $($pdbId.Age) (a larger PDB age is legitimate only for an incrementally linked image, which a release is not)."
    }
    Write-Passed "age equal - $($peId.Age)"
}

function Invoke-WindowsNativeSymbolChecks([string] $binaryPath, [string] $symbolPath) {
    if (-not (Test-Path -LiteralPath $binaryPath -PathType Leaf)) { Fail 'binary exists' "binary not found: $binaryPath" }
    try {
        $peId = Get-PeCodeViewId $binaryPath
    } catch {
        $why = $_.Exception.Message
        if ($why -like 'not a PE file*') { Fail 'binary is a PE file' "$binaryPath is not a PE executable: $why" }
        Fail 'PE has a CodeView entry' "$binaryPath has none: $why"
    }
    Write-Passed "PE has a CodeView entry - GUID $($peId.Guid), age $($peId.Age), pdb path $($peId.PdbPath)"

    if (-not (Test-Path -LiteralPath $symbolPath -PathType Leaf)) {
        Fail 'symbol file exists' "symbol file not found: $symbolPath (no .pdb beside the binary)."
    }
    $stream = [System.IO.File]::OpenRead($symbolPath)
    try {
        try {
            $pdbId = Read-MsfPdbId $stream
        } catch {
            Fail 'PDB is MSF 7.00' "$symbolPath`: $($_.Exception.Message)"
        }
    } finally { $stream.Dispose() }
    Write-Passed "PDB is MSF 7.00 - $($pdbId.StreamCount) streams, block size $($pdbId.BlockSize), info stream version $($pdbId.Version)"

    Test-GuidAndAge $peId $pdbId
    Test-Disassembly $binaryPath
}

# --- Self-test -------------------------------------------------------------------------------------

# A minimal PE32+ image whose only content is a debug directory with one CodeView RSDS record.
function New-PeBytes([Guid] $guid, [int] $age, [bool] $withCodeView = $true) {
    $bytes = [byte[]]::new(0x400)
    function Put([byte[]] $into, [int] $at, [byte[]] $value) { [Array]::Copy($value, 0, $into, $at, $value.Length) }
    $u16 = { param($v) [BitConverter]::GetBytes([uint16]$v) }
    $u32 = { param($v) [BitConverter]::GetBytes([uint32]$v) }
    Put $bytes 0 ([byte[]](0x4D, 0x5A))
    Put $bytes 0x3C (& $u32 0x40)
    Put $bytes 0x40 ([byte[]](0x50, 0x45, 0, 0))
    Put $bytes 0x44 (& $u16 0x8664)          # machine
    Put $bytes 0x46 (& $u16 1)               # sections
    Put $bytes 0x54 (& $u16 0xF0)            # optional header size
    Put $bytes 0x56 (& $u16 0x22)            # characteristics
    $optional = 0x58
    Put $bytes $optional (& $u16 0x20B)
    Put $bytes ($optional + 32) (& $u32 0x1000)   # section alignment
    Put $bytes ($optional + 36) (& $u32 0x200)    # file alignment
    Put $bytes ($optional + 56) (& $u32 0x2000)   # size of image
    Put $bytes ($optional + 60) (& $u32 0x200)    # size of headers
    Put $bytes ($optional + 68) (& $u16 3)        # subsystem
    Put $bytes ($optional + 108) (& $u32 16)      # number of data directories
    if ($withCodeView) {
        Put $bytes ($optional + 112 + 6 * 8) (& $u32 0x1000)   # debug directory RVA
        Put $bytes ($optional + 112 + 6 * 8 + 4) (& $u32 28)
    }
    $section = $optional + 0xF0
    Put $bytes $section ([System.Text.Encoding]::ASCII.GetBytes('.rdata'))
    Put $bytes ($section + 8) (& $u32 0x200)      # virtual size
    Put $bytes ($section + 12) (& $u32 0x1000)    # virtual address
    Put $bytes ($section + 16) (& $u32 0x200)     # raw size
    Put $bytes ($section + 20) (& $u32 0x200)     # raw pointer
    $path = [System.Text.Encoding]::UTF8.GetBytes("C:\build\surl.pdb`0")
    $data = [byte[]]([System.Text.Encoding]::ASCII.GetBytes('RSDS') + $guid.ToByteArray() + (& $u32 $age) + $path)
    Put $bytes 0x200 (& $u32 0)
    Put $bytes 0x204 (& $u32 0x12345678)
    Put $bytes 0x20C (& $u32 2)                   # type CodeView
    Put $bytes 0x210 (& $u32 $data.Length)
    Put $bytes 0x214 (& $u32 0x101C)
    Put $bytes 0x218 (& $u32 0x21C)
    Put $bytes 0x21C $data
    return , $bytes
}

# A valid MSF 7.00 file with 512-byte blocks: 0 superblock, 1 and 2 free maps, 3 info stream (stream 1),
# 4 stream 0, 5 the stream directory, 6 the directory block map.
function New-MsfBytes([Guid] $guid, [int] $age) {
    $blockSize = 512
    $file = [byte[]]::new(7 * $blockSize)
    [Array]::Copy($MsfSignature, 0, $file, 0, $MsfSignature.Length)
    # Directory: stream count, sizes of stream 0 and 1, block list of stream 0, then of stream 1.
    $directory = [System.Collections.Generic.List[byte]]::new()
    foreach ($v in [uint32]2, [uint32]4, [uint32]$PdbInfoStreamHeaderLength, [uint32]4, [uint32]3) {
        $directory.AddRange([BitConverter]::GetBytes([uint32]$v))
    }
    $set = {
        param($at, $value)
        [Array]::Copy([BitConverter]::GetBytes([uint32]$value), 0, $file, $at, 4)
    }
    & $set 32 $blockSize
    & $set 36 1                      # free block map block
    & $set 40 7                      # block count
    & $set 44 $directory.Count      # directory byte count
    & $set 52 6                      # block map block
    [Array]::Copy($directory.ToArray(), 0, $file, 5 * $blockSize, $directory.Count)
    & $set (6 * $blockSize) 5
    $info = [byte[]]([BitConverter]::GetBytes([uint32]20000404) + [BitConverter]::GetBytes([uint32]1) + [BitConverter]::GetBytes([uint32]$age) + $guid.ToByteArray())
    [Array]::Copy($info, 0, $file, 3 * $blockSize, $info.Length)
    return , $file
}

function Invoke-SelfTest {
    $results = [System.Collections.Generic.List[string]]::new()
    $failures = [System.Collections.Generic.List[string]]::new()
    function Assert-That([string] $name, [bool] $condition) {
        if ($condition) { $results.Add("ok   $name") } else { $failures.Add("FAIL $name") }
    }
    function Assert-Throws([string] $name, [scriptblock] $action, [string] $messagePattern) {
        try { & $action; $failures.Add("FAIL $name (did not throw)") }
        catch { Assert-That "$name (threw: $($_.Exception.Message))" ($_.Exception.Message -match $messagePattern) }
    }

    $guid = [Guid]::Parse('0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0')
    $otherGuid = [Guid]::Parse('ffffffff-4b5a-6978-8796-a5b4c3d2e1f0')

    # CodeView
    $pe = Get-PeCodeViewIdFromBytes (New-PeBytes $guid 7)
    Assert-That 'PE CodeView: GUID read' ($pe.Guid -eq $guid)
    Assert-That 'PE CodeView: age read' ($pe.Age -eq 7)
    Assert-That 'PE CodeView: pdb path read' ($pe.PdbPath -eq 'C:\build\surl.pdb')
    Assert-Throws 'PE with no debug directory' { Get-PeCodeViewIdFromBytes (New-PeBytes $guid 7 $false) } 'no CodeView entry'
    Assert-Throws 'not a PE file' { Get-PeCodeViewIdFromBytes ([byte[]](1..200)) } 'not a PE file'

    # MSF
    $good = New-MsfBytes $guid 7
    $pdb = Read-MsfPdbId ([System.IO.MemoryStream]::new($good))
    Assert-That 'MSF: GUID read from stream 1' ($pdb.Guid -eq $guid)
    Assert-That 'MSF: age read from stream 1' ($pdb.Age -eq 7)
    Assert-That 'MSF: stream count read' ($pdb.StreamCount -eq 2)
    Assert-Throws 'MSF: wrong signature' { Read-MsfPdbId ([System.IO.MemoryStream]::new([byte[]]::new(4096))) } 'not an MSF 7.00'
    Assert-Throws 'MSF: truncated before the stream directory' { Read-MsfPdbId ([System.IO.MemoryStream]::new([byte[]]$good[0..(5 * 512 - 1)])) } 'truncated MSF'
    Assert-Throws 'MSF: file shorter than the superblock' { Read-MsfPdbId ([System.IO.MemoryStream]::new([byte[]]$good[0..20])) } 'truncated MSF'
    $badDirectory = [byte[]]$good.Clone()
    [Array]::Copy([BitConverter]::GetBytes([uint32]1), 0, $badDirectory, 5 * 512, 4)   # one stream: no info stream
    Assert-Throws 'MSF: directory with too few streams' { Read-MsfPdbId ([System.IO.MemoryStream]::new($badDirectory)) } 'too few for the PDB info stream'

    # GUID and age comparison
    $same = { param($a, $b) try { Test-GuidAndAge $a $b | Out-Null; $true } catch { $false } }
    Assert-That 'compare: equal GUID and age pass' (& $same $pe $pdb)
    $otherPdb = Read-MsfPdbId ([System.IO.MemoryStream]::new((New-MsfBytes $otherGuid 7)))
    Assert-That 'compare: a PDB with another GUID fails' (-not (& $same $pe $otherPdb))
    Assert-Throws 'compare: the GUID failure names the mismatch' { Test-GuidAndAge $pe $otherPdb | Out-Null } 'GUID mismatch'
    $olderPdb = Read-MsfPdbId ([System.IO.MemoryStream]::new((New-MsfBytes $guid 8)))
    Assert-Throws 'compare: a PDB with another age fails' { Test-GuidAndAge $pe $olderPdb | Out-Null } 'age mismatch'

    # Disassembly line counting, over a fixture of dumpbin's /disasm:nobytes layout.
    $fixture = @(
        'Dump of file surl.exe', '', 'File Type: EXECUTABLE IMAGE', '', '  main:',
        '  0000000140001000: sub         rsp,28h', '  0000000140001004: call        0000000140002000',
        '  0000000140001009: add         rsp,28h', '  000000014000100D: ret'
    )
    $counted = Measure-Disassembly (@($fixture[0..3]) + 'main:' + @($fixture[5..8]))
    Assert-That 'disassembly: instruction lines counted' ($counted.Instructions -eq 4)
    Assert-That 'disassembly: label counted, headers not' ($counted.Labels -eq 1)
    $none = Measure-Disassembly @('Dump of file surl.exe', '', 'File Type: EXECUTABLE IMAGE')
    Assert-That 'disassembly: a header-only output has no instructions or labels' ($none.Instructions -eq 0 -and $none.Labels -eq 0)

    if (-not $SkipDisassembly) {
        # Live: dumpbin must be findable, otherwise the self-test says so rather than skipping.
        try { $dumpbin = Find-Dumpbin; Assert-That "dumpbin found ($dumpbin)" $true }
        catch { Assert-That "dumpbin found ($($_.Exception.Message))" $false }
    }

    $results | ForEach-Object { Write-Output $_ }
    if ($failures.Count -gt 0) {
        $failures | ForEach-Object { Write-Output $_ }
        throw "self-test: $($failures.Count) of $($results.Count + $failures.Count) checks failed."
    }
    Write-Output "self-test passed: $($results.Count) checks."
}

# --- Main ------------------------------------------------------------------------------------------

try {
    if ($SelfTest) {
        Invoke-SelfTest
    } else {
        if (-not $SymbolFile) { $SymbolFile = [System.IO.Path]::ChangeExtension($Binary, '.pdb') }
        Invoke-NativeSymbolChecks $Binary $SymbolFile
        Write-Output 'native symbols ok'
    }
    exit 0
} catch {
    Write-Output "FAIL $($_.Exception.Message)"
    exit 1
}
