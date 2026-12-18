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

    Linux (BL-2929). The executable is a stripped ELF file and its symbol file a ".dbg" beside it (an
    ELF file holding only the debug sections). The ELF files are parsed by hand from their bytes.
      1. build id present            - the binary has a .note.gnu.build-id note (type NT_GNU_BUILD_ID).
      2. debuglink names the .dbg    - the binary's .gnu_debuglink section names the symbol file.
      3. build id equal              - the symbol file's build id equals the binary's.
      4. disassembly produced        - objdump -d of the 512 bytes at the ELF entry point prints at
                                       least ten instruction lines. objdump must be on PATH.
    macOS (BL-2929). The executable is a Mach-O file (thin, or fat with one slice per architecture) and
    its symbol file a ".dSYM" bundle beside it, whose DWARF Mach-O is
    <name>.dSYM/Contents/Resources/DWARF/<binary name>.
      1. UUID present                - the binary has an LC_UUID load command (one per architecture).
      2. UUID equal                  - the DWARF Mach-O holds the same UUID for each architecture.
      3. disassembly produced        - otool -tv prints, in its first 200 lines, at least ten
                                       instruction lines. otool must be on PATH.
    A missing objdump or otool exits 1 naming the tool; a Linux binary with no .dbg and a macOS binary
    with no .dSYM exit 1 with different messages.

    Get-NativeSymbolsPlatform names the platform and Invoke-NativeSymbolChecks dispatches on it.

.PARAMETER Binary
    The native executable (surl.exe on Windows).

.PARAMETER SymbolFile
    Its symbol file: the .pdb on Windows, the .dbg on Linux, the .dSYM bundle directory on macOS.
    Defaults to the binary's name with that extension (surl.exe -> surl.pdb, surl -> surl.dbg,
    surl -> surl.dSYM), beside the binary.

.PARAMETER SelfTest
    Runs the PE CodeView, MSF, ELF and Mach-O parsers and the disassembly line counters over bytes
    and text built in memory (valid, truncated and mismatching), on any operating system, and exits
    0 or 1. Needs neither a binary nor any tool.

.PARAMETER SkipDisassembly
    Only with -SelfTest: skips the live dumpbin run the self-test makes when dumpbin is present.
    A real check never skips disassembly.

.EXAMPLE
    pwsh ./Test-NativeSymbols.ps1 -Binary publish\surl.exe -SymbolFile publish\surl.pdb

.EXAMPLE
    pwsh ./Test-NativeSymbols.ps1 -Binary publish/surl -SymbolFile publish/surl.dbg

.EXAMPLE
    pwsh ./Test-NativeSymbols.ps1 -Binary publish/surl -SymbolFile publish/surl.dSYM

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

# --- Platform seam ---------------------------------------------------------------------------------

function Get-NativeSymbolsPlatform {
    if ($IsWindows) { 'windows' } elseif ($IsLinux) { 'linux' } elseif ($IsMacOS) { 'macos' } else { 'unknown' }
}

function Invoke-NativeSymbolChecks([string] $binaryPath, [string] $symbolPath) {
    $platform = Get-NativeSymbolsPlatform
    switch ($platform) {
        'windows' { Invoke-WindowsNativeSymbolChecks $binaryPath $symbolPath }
        'linux'   { Invoke-LinuxNativeSymbolChecks $binaryPath $symbolPath }
        'macos'   { Invoke-MacOSNativeSymbolChecks $binaryPath $symbolPath }
        default   { Fail 'platform' "no native symbol check for '$platform'." }
    }
}

function Get-DefaultSymbolFile([string] $binaryPath) {
    switch (Get-NativeSymbolsPlatform) {
        'linux'   { return "$binaryPath.dbg" }
        'macos'   { return "$binaryPath.dSYM" }
        default   { return [System.IO.Path]::ChangeExtension($binaryPath, '.pdb') }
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
    return Read-ToolOutputLines $dumpbin @('/nologo', '/disasm:nobytes', '/section:.text', $binaryPath) $lineCount
}

# Starts one tool and returns its first $lineCount lines of standard output (fewer if it prints fewer or
# the timeout passes), then kills that process alone.
function Read-ToolOutputLines([string] $tool, [string[]] $arguments, [int] $lineCount) {
    $info = [System.Diagnostics.ProcessStartInfo]::new($tool)
    foreach ($argument in $arguments) { $info.ArgumentList.Add($argument) }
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

# --- Linux and macOS: shared helpers ---------------------------------------------------------------

function Read-StreamRange([System.IO.Stream] $stream, [long] $offset, [int] $count, [string] $what, [string] $format) {
    if ($offset -lt 0 -or $count -lt 0 -or ($offset + $count) -gt $stream.Length) {
        throw "truncated $format file: $what ($count bytes at offset $offset) lies beyond the file's $($stream.Length) bytes"
    }
    $null = $stream.Seek($offset, [System.IO.SeekOrigin]::Begin)
    $buffer = [byte[]]::new($count)
    $done = 0
    while ($done -lt $count) {
        $read = $stream.Read($buffer, $done, $count - $done)
        if ($read -le 0) { throw "truncated $format file: could not read $what" }
        $done += $read
    }
    return , $buffer
}

function Format-HexBytes([byte[]] $bytes) {
    return (($bytes | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Format-Uuid([byte[]] $bytes) {
    $hex = (Format-HexBytes $bytes).ToUpperInvariant()
    return "$($hex.Substring(0, 8))-$($hex.Substring(8, 4))-$($hex.Substring(12, 4))-$($hex.Substring(16, 4))-$($hex.Substring(20))"
}

function Find-RequiredTool([string] $name) {
    $found = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $found) { Fail $name "$name not found on PATH; it is needed to disassemble the binary." }
    return $found.Source
}

# --- Linux: ELF build id and debuglink -------------------------------------------------------------

# Reads an ELF file's header, section headers and the two sections that matter. Returns Entry (the
# entry point address), Machine, BuildId (lowercase hex, or $null) and DebugLinkName / DebugLinkCrc
# (or $null). Throws 'not an ELF file', 'big-endian ELF' or 'truncated ELF file'.
function Read-ElfIdentity([System.IO.Stream] $stream) {
    if ($stream.Length -lt 52) { throw "not an ELF file (only $($stream.Length) bytes)" }
    $header = Read-StreamRange $stream 0 52 'the ELF header' 'ELF'
    if ($header[0] -ne 0x7F -or $header[1] -ne 0x45 -or $header[2] -ne 0x4C -or $header[3] -ne 0x46) { throw 'not an ELF file (magic 7F "ELF" missing)' }
    $is64 = switch ($header[4]) { 1 { $false } 2 { $true } default { throw "not an ELF file (class byte $($header[4]) is neither 1 nor 2)" } }
    if ($header[5] -ne 1) { throw 'big-endian ELF files are not supported (every Surl target is little-endian)' }
    if ($is64) { $header = Read-StreamRange $stream 0 64 'the ELF header' 'ELF' }

    $machine = [BitConverter]::ToUInt16($header, 0x12)
    if ($is64) {
        $entry = [BitConverter]::ToUInt64($header, 0x18); $sectionTable = [BitConverter]::ToUInt64($header, 0x28)
        $entrySize = [BitConverter]::ToUInt16($header, 0x3A); $sectionCount = [BitConverter]::ToUInt16($header, 0x3C); $namesIndex = [BitConverter]::ToUInt16($header, 0x3E)
        $minimumEntrySize = 64
    } else {
        $entry = [BitConverter]::ToUInt32($header, 0x18); $sectionTable = [BitConverter]::ToUInt32($header, 0x20)
        $entrySize = [BitConverter]::ToUInt16($header, 0x2E); $sectionCount = [BitConverter]::ToUInt16($header, 0x30); $namesIndex = [BitConverter]::ToUInt16($header, 0x32)
        $minimumEntrySize = 40
    }
    $result = [pscustomobject]@{ Entry = $entry; Machine = $machine; BuildId = $null; DebugLinkName = $null; DebugLinkCrc = $null }
    if ($sectionCount -eq 0 -or $sectionTable -eq 0) { return $result }
    if ($entrySize -lt $minimumEntrySize -or $namesIndex -ge $sectionCount) { throw "truncated ELF file: the section header table is implausible (entry size $entrySize, names section $namesIndex of $sectionCount)" }

    $table = Read-StreamRange $stream ([long]$sectionTable) ($sectionCount * $entrySize) 'the section header table' 'ELF'
    $sections = foreach ($i in 0..($sectionCount - 1)) {
        $at = $i * $entrySize
        if ($is64) { $offset = [BitConverter]::ToUInt64($table, $at + 0x18); $size = [BitConverter]::ToUInt64($table, $at + 0x20) }
        else { $offset = [BitConverter]::ToUInt32($table, $at + 0x10); $size = [BitConverter]::ToUInt32($table, $at + 0x14) }
        [pscustomobject]@{ NameOffset = [BitConverter]::ToUInt32($table, $at); Type = [BitConverter]::ToUInt32($table, $at + 4); Offset = $offset; Size = $size }
    }
    $names = $sections[$namesIndex]
    if ($names.Size -gt 16MB) { throw "truncated ELF file: the section name table claims $($names.Size) bytes" }
    $nameBytes = Read-StreamRange $stream ([long]$names.Offset) ([int]$names.Size) 'the section name table' 'ELF'
    $nameOf = {
        param($section)
        if ($section.NameOffset -ge $nameBytes.Length) { return '' }
        $end = [Array]::IndexOf($nameBytes, [byte]0, [int]$section.NameOffset)
        if ($end -lt 0) { $end = $nameBytes.Length }
        return [System.Text.Encoding]::ASCII.GetString($nameBytes, [int]$section.NameOffset, $end - [int]$section.NameOffset)
    }
    foreach ($section in $sections) {
        $name = & $nameOf $section
        if ($section.Type -eq 8 -or $section.Size -eq 0) { continue }   # SHT_NOBITS and empty sections hold nothing to read
        if ($name -eq '.note.gnu.build-id' -and $section.Type -eq 7 -and $null -eq $result.BuildId) {
            if ($section.Size -gt 4096) { throw "truncated ELF file: the build id note claims $($section.Size) bytes" }
            $result.BuildId = Select-GnuBuildId (Read-StreamRange $stream ([long]$section.Offset) ([int]$section.Size) 'the build id note' 'ELF')
        } elseif ($name -eq '.gnu_debuglink' -and $null -eq $result.DebugLinkName) {
            if ($section.Size -gt 4096) { throw "truncated ELF file: the debuglink section claims $($section.Size) bytes" }
            $link = Read-StreamRange $stream ([long]$section.Offset) ([int]$section.Size) 'the debuglink section' 'ELF'
            $end = [Array]::IndexOf($link, [byte]0)
            if ($end -lt 0) { throw 'not a .gnu_debuglink section (no terminating NUL in the file name)' }
            $result.DebugLinkName = [System.Text.Encoding]::UTF8.GetString($link, 0, $end)
            $crcAt = [int]([math]::Ceiling(($end + 1) / 4.0) * 4)
            if ($crcAt + 4 -le $link.Length) { $result.DebugLinkCrc = [BitConverter]::ToUInt32($link, $crcAt) }
        }
    }
    return $result
}

# The descriptor of the first NT_GNU_BUILD_ID (type 3, owner "GNU") note in a note section, as hex; $null if none.
function Select-GnuBuildId([byte[]] $notes) {
    $at = 0
    while ($at + 12 -le $notes.Length) {
        $nameSize = [BitConverter]::ToUInt32($notes, $at)
        $descriptorSize = [BitConverter]::ToUInt32($notes, $at + 4)
        $type = [BitConverter]::ToUInt32($notes, $at + 8)
        $nameAt = $at + 12
        $descriptorAt = $nameAt + 4 * [int][math]::Ceiling($nameSize / 4.0)
        if ($descriptorAt + $descriptorSize -gt $notes.Length) { throw 'truncated ELF file: a note runs past the end of its section' }
        if ($type -eq 3 -and $nameSize -eq 4 -and [System.Text.Encoding]::ASCII.GetString($notes, $nameAt, 3) -eq 'GNU') {
            return Format-HexBytes ([byte[]]$notes[$descriptorAt..($descriptorAt + $descriptorSize - 1)])
        }
        $at = $descriptorAt + 4 * [int][math]::Ceiling($descriptorSize / 4.0)
    }
    return $null
}

function Get-ElfIdentity([string] $path) {
    $stream = [System.IO.File]::OpenRead($path)
    try { return Read-ElfIdentity $stream } finally { $stream.Dispose() }
}

# Counts the instruction lines in `objdump -d --no-show-raw-insn` output: "  401000:<tab>sub    $0x8,%rsp".
function Measure-ObjdumpInstructions([string[]] $lines) {
    $count = 0
    foreach ($line in $lines) { if ($line -match '^\s+[0-9a-f]+:\s+[a-z][a-z0-9._]*(\s|$)') { $count++ } }
    return $count
}

function Test-ElfDisassembly([string] $binaryPath, $elf) {
    $check = 'disassembly produced'
    $objdump = Find-RequiredTool 'objdump'
    $start = '0x{0:x}' -f $elf.Entry
    $stop = '0x{0:x}' -f ($elf.Entry + 512)
    $lines = Read-ToolOutputLines $objdump @('-d', '--no-show-raw-insn', "--start-address=$start", "--stop-address=$stop", $binaryPath) $DisassemblyLinesRead
    $count = Measure-ObjdumpInstructions $lines
    if ($count -lt $DisassemblyInstructionsRequired) {
        Fail $check "objdump -d printed $count instruction lines for the 512 bytes at the entry point $start, fewer than $DisassemblyInstructionsRequired."
    }
    Write-Passed "$check - $count instruction lines for the 512 bytes at the entry point $start"
}

function Test-ElfBuildIdAndDebugLink($binaryElf, $symbolElf, [string] $symbolName) {
    if (-not $binaryElf.BuildId) { Fail 'build id present' 'the binary has no .note.gnu.build-id note (was it linked with --build-id?).' }
    Write-Passed "build id present - $($binaryElf.BuildId)"
    if (-not $binaryElf.DebugLinkName) { Fail 'debuglink names the .dbg' 'the binary has no .gnu_debuglink section, so a debugger cannot find its symbol file.' }
    if ($binaryElf.DebugLinkName -ne $symbolName) {
        Fail 'debuglink names the .dbg' "the binary's .gnu_debuglink names '$($binaryElf.DebugLinkName)' but the symbol file is '$symbolName'."
    }
    Write-Passed "debuglink names the .dbg - $symbolName (crc 0x$('{0:x8}' -f $binaryElf.DebugLinkCrc))"
    if (-not $symbolElf.BuildId) { Fail 'build id equal' "the symbol file '$symbolName' has no .note.gnu.build-id note." }
    if ($binaryElf.BuildId -ne $symbolElf.BuildId) {
        Fail 'build id equal' "build id mismatch: the binary's is $($binaryElf.BuildId) but the symbol file's is $($symbolElf.BuildId); this .dbg was not built with this binary."
    }
    Write-Passed "build id equal - $($binaryElf.BuildId)"
}

function Invoke-LinuxNativeSymbolChecks([string] $binaryPath, [string] $symbolPath) {
    if (-not (Test-Path -LiteralPath $binaryPath -PathType Leaf)) { Fail 'binary exists' "binary not found: $binaryPath" }
    if (-not (Test-Path -LiteralPath $symbolPath -PathType Leaf)) {
        Fail 'symbol file exists' "symbol file not found: $symbolPath (no .dbg beside the binary)."
    }
    try { $binaryElf = Get-ElfIdentity $binaryPath } catch { Fail 'binary is an ELF file' "$binaryPath`: $($_.Exception.Message)" }
    try { $symbolElf = Get-ElfIdentity $symbolPath } catch { Fail 'symbol file is an ELF file' "$symbolPath`: $($_.Exception.Message)" }
    Test-ElfBuildIdAndDebugLink $binaryElf $symbolElf ([System.IO.Path]::GetFileName($symbolPath))
    Test-ElfDisassembly $binaryPath $binaryElf
}

# --- macOS: Mach-O UUID ----------------------------------------------------------------------------

function Read-UInt32BigEndian([byte[]] $bytes, [int] $at) {
    return ([uint32]$bytes[$at] -shl 24) -bor ([uint32]$bytes[$at + 1] -shl 16) -bor ([uint32]$bytes[$at + 2] -shl 8) -bor [uint32]$bytes[$at + 3]
}

# Reads the LC_UUID of one thin Mach-O image that starts at $imageOffset. Returns CpuType and Uuid (hex), Uuid $null if none.
function Read-ThinMachOUuid([System.IO.Stream] $stream, [long] $imageOffset) {
    $header = Read-StreamRange $stream $imageOffset 32 'the Mach-O header' 'Mach-O'
    $magic = [BitConverter]::ToUInt32($header, 0)
    if ($magic -eq 0xFEEDFACFu) { $headerSize = 32 } elseif ($magic -eq 0xFEEDFACEu) { $headerSize = 28 } else { throw 'not a Mach-O file (little-endian magic FEEDFACE or FEEDFACF missing)' }
    $cpuType = [BitConverter]::ToUInt32($header, 4)
    $commandCount = [BitConverter]::ToUInt32($header, 16)
    $commandBytes = [BitConverter]::ToUInt32($header, 20)
    if ($commandBytes -gt 16MB) { throw "truncated Mach-O file: the load commands claim $commandBytes bytes" }
    $commands = Read-StreamRange $stream ($imageOffset + $headerSize) ([int]$commandBytes) 'the load commands' 'Mach-O'
    $at = 0
    for ($i = 0; $i -lt $commandCount; $i++) {
        if ($at + 8 -gt $commands.Length) { throw 'truncated Mach-O file: a load command lies beyond the load command area' }
        $command = [BitConverter]::ToUInt32($commands, $at)
        $size = [BitConverter]::ToUInt32($commands, $at + 4)
        if ($size -lt 8 -or $at + $size -gt $commands.Length) { throw "truncated Mach-O file: load command $i has size $size" }
        if ($command -eq 0x1B) {   # LC_UUID
            if ($size -lt 24) { throw "truncated Mach-O file: LC_UUID has size $size" }
            return [pscustomobject]@{ CpuType = $cpuType; Uuid = Format-HexBytes ([byte[]]$commands[($at + 8)..($at + 23)]) }
        }
        $at += $size
    }
    return [pscustomobject]@{ CpuType = $cpuType; Uuid = $null }
}

# Returns one { CpuType; Uuid } per image: one for a thin file, one per slice for a fat file.
function Read-MachOUuids([System.IO.Stream] $stream) {
    if ($stream.Length -lt 32) { throw "not a Mach-O file (only $($stream.Length) bytes)" }
    $first = Read-StreamRange $stream 0 8 'the Mach-O magic' 'Mach-O'
    if ((Read-UInt32BigEndian $first 0) -ne 0xCAFEBABEu) { return , @(Read-ThinMachOUuid $stream 0) }
    $sliceCount = Read-UInt32BigEndian $first 4
    if ($sliceCount -lt 1 -or $sliceCount -gt 16) { throw "not a Mach-O file (fat header names $sliceCount slices)" }
    $entries = Read-StreamRange $stream 8 (20 * [int]$sliceCount) 'the fat architecture table' 'Mach-O'
    $slices = foreach ($i in 0..([int]$sliceCount - 1)) { Read-ThinMachOUuid $stream ([long](Read-UInt32BigEndian $entries (20 * $i + 8))) }
    return , @($slices)
}

function Get-MachOUuids([string] $path) {
    $stream = [System.IO.File]::OpenRead($path)
    try { return , @(Read-MachOUuids $stream) } finally { $stream.Dispose() }
}

function Get-CpuName([uint32] $cpuType) {
    switch ($cpuType) { 0x0100000C { 'arm64' } 0x01000007 { 'x86_64' } 0x0000000C { 'arm' } 0x00000007 { 'i386' } default { 'cpu 0x{0:x}' -f $cpuType } }
}

# Requires every image of the binary to have a UUID, and the DWARF Mach-O to hold the same UUID for the same CPU.
function Test-MachOUuidsEqual($binaryImages, $symbolImages) {
    foreach ($image in $binaryImages) {
        $cpu = Get-CpuName $image.CpuType
        if (-not $image.Uuid) { Fail 'UUID present' "the binary's $cpu image has no LC_UUID load command." }
        Write-Passed "UUID present - $cpu $(Format-Uuid ([Convert]::FromHexString($image.Uuid)))"
    }
    foreach ($image in $binaryImages) {
        $cpu = Get-CpuName $image.CpuType
        $match = @($symbolImages | Where-Object { $_.CpuType -eq $image.CpuType })
        if ($match.Count -eq 0) { Fail 'UUID equal' "the .dSYM's DWARF file has no $cpu image to match the binary's." }
        if ($match[0].Uuid -ne $image.Uuid) {
            Fail 'UUID equal' "UUID mismatch for $cpu`: the binary's is $(Format-Uuid ([Convert]::FromHexString($image.Uuid))) but the .dSYM's is $(if ($match[0].Uuid) { Format-Uuid ([Convert]::FromHexString($match[0].Uuid)) } else { 'absent' }); this .dSYM was not built with this binary."
        }
        Write-Passed "UUID equal - $cpu $(Format-Uuid ([Convert]::FromHexString($image.Uuid)))"
    }
}

# Counts the instruction lines in `otool -tv` output: "0000000100003f50<tab>pushq<tab>%rbp".
function Measure-OtoolInstructions([string[]] $lines) {
    $count = 0
    foreach ($line in $lines) { if ($line -match '^[0-9a-f]{8,16}\s+[a-z][a-z0-9._]*(\s|$)') { $count++ } }
    return $count
}

function Test-MachODisassembly([string] $binaryPath) {
    $check = 'disassembly produced'
    $otool = Find-RequiredTool 'otool'
    $lines = Read-ToolOutputLines $otool @('-tv', $binaryPath) $DisassemblyLinesRead
    $count = Measure-OtoolInstructions $lines
    if ($count -lt $DisassemblyInstructionsRequired) {
        Fail $check "otool -tv printed $count instruction lines in its first $($lines.Count) lines, fewer than $DisassemblyInstructionsRequired."
    }
    Write-Passed "$check - $count instruction lines in the first $($lines.Count) lines"
}

# The DWARF Mach-O inside a .dSYM bundle: Contents/Resources/DWARF/<binary name>, or the only file there.
function Find-DsymDwarfFile([string] $dsymPath, [string] $binaryName) {
    $folder = Join-Path $dsymPath 'Contents/Resources/DWARF'
    if (-not (Test-Path -LiteralPath $folder -PathType Container)) { Fail 'DWARF file exists' "$dsymPath has no Contents/Resources/DWARF folder." }
    $named = Join-Path $folder $binaryName
    if (Test-Path -LiteralPath $named -PathType Leaf) { return $named }
    $files = @(Get-ChildItem -LiteralPath $folder -File)
    if ($files.Count -eq 1) { return $files[0].FullName }
    Fail 'DWARF file exists' "$folder holds no file named $binaryName and $($files.Count) other files."
}

function Invoke-MacOSNativeSymbolChecks([string] $binaryPath, [string] $symbolPath) {
    if (-not (Test-Path -LiteralPath $binaryPath -PathType Leaf)) { Fail 'binary exists' "binary not found: $binaryPath" }
    if (-not (Test-Path -LiteralPath $symbolPath -PathType Container)) {
        Fail 'symbol bundle exists' "symbol bundle not found: $symbolPath (no .dSYM directory beside the binary)."
    }
    try { $binaryImages = Get-MachOUuids $binaryPath } catch { Fail 'binary is a Mach-O file' "$binaryPath`: $($_.Exception.Message)" }
    $dwarfPath = Find-DsymDwarfFile $symbolPath ([System.IO.Path]::GetFileName($binaryPath))
    try { $symbolImages = Get-MachOUuids $dwarfPath } catch { Fail 'DWARF file is a Mach-O file' "$dwarfPath`: $($_.Exception.Message)" }
    Test-MachOUuidsEqual $binaryImages $symbolImages
    Test-MachODisassembly $binaryPath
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

function Put-Bytes([byte[]] $into, [int] $at, [byte[]] $value) { [Array]::Copy($value, 0, $into, $at, $value.Length) }

# A minimal little-endian ELF file with the sections null, .note.gnu.build-id, .gnu_debuglink (when a name
# is given) and .shstrtab. $buildId $null leaves the note section out.
function New-ElfBytes([byte[]] $buildId, [string] $debugLinkName, [bool] $is64 = $true, [uint32] $entry = 0x1040) {
    $file = [byte[]]::new(0x400)
    $names = [byte[]]([byte[]]@(0) + [System.Text.Encoding]::ASCII.GetBytes(".note.gnu.build-id`0.gnu_debuglink`0.shstrtab`0"))
    $noteName = 1; $linkName = 20; $tableName = 35
    $notesAt = 0x80; $linkAt = 0xC0; $namesAt = 0x100; $tableAt = 0x200
    $sections = [System.Collections.Generic.List[object]]::new()
    $sections.Add(@(0, 0, 0, 0))
    if ($null -ne $buildId) {
        $note = [byte[]]([BitConverter]::GetBytes([uint32]4) + [BitConverter]::GetBytes([uint32]$buildId.Length) + [BitConverter]::GetBytes([uint32]3) + [System.Text.Encoding]::ASCII.GetBytes("GNU`0") + $buildId)
        Put-Bytes $file $notesAt $note
        $sections.Add(@($noteName, 7, $notesAt, $note.Length))
    }
    if ($debugLinkName) {
        $nameBytes = [System.Text.Encoding]::UTF8.GetBytes($debugLinkName + "`0")
        $link = [byte[]]::new(4 * [int][math]::Ceiling($nameBytes.Length / 4.0) + 4)
        Put-Bytes $link 0 $nameBytes
        Put-Bytes $link ($link.Length - 4) ([BitConverter]::GetBytes([uint32]0xCAFE0001u))
        Put-Bytes $file $linkAt $link
        $sections.Add(@($linkName, 1, $linkAt, $link.Length))
    }
    Put-Bytes $file $namesAt $names
    $sections.Add(@($tableName, 3, $namesAt, $names.Length))
    $entrySize = if ($is64) { 64 } else { 40 }
    for ($i = 0; $i -lt $sections.Count; $i++) {
        $at = $tableAt + $i * $entrySize
        Put-Bytes $file $at ([BitConverter]::GetBytes([uint32]$sections[$i][0]))
        Put-Bytes $file ($at + 4) ([BitConverter]::GetBytes([uint32]$sections[$i][1]))
        if ($is64) {
            Put-Bytes $file ($at + 0x18) ([BitConverter]::GetBytes([uint64]$sections[$i][2]))
            Put-Bytes $file ($at + 0x20) ([BitConverter]::GetBytes([uint64]$sections[$i][3]))
        } else {
            Put-Bytes $file ($at + 0x10) ([BitConverter]::GetBytes([uint32]$sections[$i][2]))
            Put-Bytes $file ($at + 0x14) ([BitConverter]::GetBytes([uint32]$sections[$i][3]))
        }
    }
    Put-Bytes $file 0 ([byte[]](0x7F, 0x45, 0x4C, 0x46, $(if ($is64) { 2 } else { 1 }), 1, 1))
    Put-Bytes $file 0x12 ([BitConverter]::GetBytes([uint16]62))
    if ($is64) {
        Put-Bytes $file 0x18 ([BitConverter]::GetBytes([uint64]$entry)); Put-Bytes $file 0x28 ([BitConverter]::GetBytes([uint64]$tableAt))
        Put-Bytes $file 0x3A ([BitConverter]::GetBytes([uint16]64)); Put-Bytes $file 0x3C ([BitConverter]::GetBytes([uint16]$sections.Count)); Put-Bytes $file 0x3E ([BitConverter]::GetBytes([uint16]($sections.Count - 1)))
    } else {
        Put-Bytes $file 0x18 ([BitConverter]::GetBytes([uint32]$entry)); Put-Bytes $file 0x20 ([BitConverter]::GetBytes([uint32]$tableAt))
        Put-Bytes $file 0x2E ([BitConverter]::GetBytes([uint16]40)); Put-Bytes $file 0x30 ([BitConverter]::GetBytes([uint16]$sections.Count)); Put-Bytes $file 0x32 ([BitConverter]::GetBytes([uint16]($sections.Count - 1)))
    }
    return , $file
}

# A thin 64-bit Mach-O image (a filler load command, then LC_UUID unless $uuid is $null), at the start of a $length-byte array.
function New-MachOBytes([byte[]] $uuid, [uint32] $cpuType = 0x0100000C, [int] $length = 0x100) {
    $file = [byte[]]::new($length)
    $commands = [System.Collections.Generic.List[byte]]::new()
    $commands.AddRange([BitConverter]::GetBytes([uint32]0x19)); $commands.AddRange([BitConverter]::GetBytes([uint32]16)); $commands.AddRange([byte[]]::new(8))
    $count = 1
    if ($null -ne $uuid) {
        $commands.AddRange([BitConverter]::GetBytes([uint32]0x1B)); $commands.AddRange([BitConverter]::GetBytes([uint32]24)); $commands.AddRange($uuid)
        $count = 2
    }
    Put-Bytes $file 0 ([BitConverter]::GetBytes([uint32]0xFEEDFACFu))
    Put-Bytes $file 4 ([BitConverter]::GetBytes([uint32]$cpuType))
    Put-Bytes $file 16 ([BitConverter]::GetBytes([uint32]$count))
    Put-Bytes $file 20 ([BitConverter]::GetBytes([uint32]$commands.Count))
    Put-Bytes $file 32 $commands.ToArray()
    return , $file
}

# A fat Mach-O file: a big-endian header and one 0x100-byte slice per (cpu type, uuid) pair, from offset 0x100.
function New-FatMachOBytes($slices) {
    $file = [byte[]]::new(0x100 * (1 + $slices.Count))
    $big = { param([uint32] $v) $b = [BitConverter]::GetBytes($v); [Array]::Reverse($b); , $b }
    Put-Bytes $file 0 (& $big 0xCAFEBABEu)
    Put-Bytes $file 4 (& $big ([uint32]$slices.Count))
    for ($i = 0; $i -lt $slices.Count; $i++) {
        Put-Bytes $file (8 + 20 * $i) (& $big ([uint32]$slices[$i].CpuType))
        Put-Bytes $file (8 + 20 * $i + 8) (& $big ([uint32](0x100 * ($i + 1))))
        Put-Bytes $file (8 + 20 * $i + 12) (& $big 0x100)
        Put-Bytes $file (0x100 * ($i + 1)) (New-MachOBytes $slices[$i].Uuid $slices[$i].CpuType)
    }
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

    # ELF build id and debuglink
    $buildId = [byte[]](1..20)
    $otherBuildId = [byte[]](1..19 + 99)
    $expectedHex = '0102030405060708090a0b0c0d0e0f1011121314'
    $elf = Read-ElfIdentity ([System.IO.MemoryStream]::new((New-ElfBytes $buildId 'surl.dbg')))
    Assert-That 'ELF64: build id read' ($elf.BuildId -eq $expectedHex)
    Assert-That 'ELF64: debuglink name read' ($elf.DebugLinkName -eq 'surl.dbg')
    Assert-That 'ELF64: debuglink crc read' ($elf.DebugLinkCrc -eq 0xCAFE0001u)
    Assert-That 'ELF64: entry point read' ($elf.Entry -eq 0x1040)
    $elf32 = Read-ElfIdentity ([System.IO.MemoryStream]::new((New-ElfBytes $buildId 'surl.dbg' $false)))
    Assert-That 'ELF32: build id and debuglink read' ($elf32.BuildId -eq $expectedHex -and $elf32.DebugLinkName -eq 'surl.dbg')
    $debugOnly = Read-ElfIdentity ([System.IO.MemoryStream]::new((New-ElfBytes $buildId $null)))
    Assert-That 'ELF: a .dbg-like file has a build id and no debuglink' ($debugOnly.BuildId -eq $expectedHex -and $null -eq $debugOnly.DebugLinkName)
    $noNote = Read-ElfIdentity ([System.IO.MemoryStream]::new((New-ElfBytes $null 'surl.dbg')))
    Assert-That 'ELF: a file with no note has no build id' ($null -eq $noNote.BuildId)
    Assert-Throws 'ELF: not an ELF file' { Read-ElfIdentity ([System.IO.MemoryStream]::new([byte[]](1..200))) } 'not an ELF file'
    Assert-Throws 'ELF: too short' { Read-ElfIdentity ([System.IO.MemoryStream]::new([byte[]](1..10))) } 'not an ELF file'
    $elfBytes = New-ElfBytes $buildId 'surl.dbg'
    Assert-Throws 'ELF: truncated before the section header table' { Read-ElfIdentity ([System.IO.MemoryStream]::new([byte[]]$elfBytes[0..0x1FF])) } 'truncated ELF'
    $bigEndian = [byte[]]$elfBytes.Clone(); $bigEndian[5] = 2
    Assert-Throws 'ELF: big-endian' { Read-ElfIdentity ([System.IO.MemoryStream]::new($bigEndian)) } 'big-endian'
    $symbolElf = $debugOnly
    $linkChecks = { param($binary, $symbol, $name) try { Test-ElfBuildIdAndDebugLink $binary $symbol $name | Out-Null; $true } catch { $false } }
    Assert-That 'ELF compare: equal build ids and a debuglink naming the .dbg pass' (& $linkChecks $elf $symbolElf 'surl.dbg')
    $otherElf = Read-ElfIdentity ([System.IO.MemoryStream]::new((New-ElfBytes $otherBuildId $null)))
    Assert-That 'ELF compare: another build id fails' (-not (& $linkChecks $elf $otherElf 'surl.dbg'))
    Assert-Throws 'ELF compare: the build id failure names the mismatch' { Test-ElfBuildIdAndDebugLink $elf $otherElf 'surl.dbg' | Out-Null } 'build id mismatch'
    Assert-Throws 'ELF compare: a debuglink naming another file fails' { Test-ElfBuildIdAndDebugLink $elf $symbolElf 'other.dbg' | Out-Null } "names 'surl.dbg' but the symbol file is 'other.dbg'"
    Assert-Throws 'ELF compare: no debuglink fails' { Test-ElfBuildIdAndDebugLink $debugOnly $symbolElf 'surl.dbg' | Out-Null } 'no .gnu_debuglink'
    Assert-Throws 'ELF compare: no build id in the binary fails' { Test-ElfBuildIdAndDebugLink $noNote $symbolElf 'surl.dbg' | Out-Null } 'no .note.gnu.build-id'

    # objdump instruction counting, over `objdump -d --no-show-raw-insn` layout
    $objdumpGood = @('', 'surl:     file format elf64-x86-64', '', 'Disassembly of section .text:', '', '0000000000001040 <_start>:') +
        @(0..11 | ForEach-Object { '    {0:x}:{1}mov    %rsp,%rbp' -f (0x1040 + 3 * $_), "`t" })
    Assert-That 'objdump: instruction lines counted, headers and labels not' ((Measure-ObjdumpInstructions $objdumpGood) -eq 12)
    Assert-That 'objdump: a header-only output has no instructions' ((Measure-ObjdumpInstructions @('', 'surl:     file format elf64-x86-64', '', 'Disassembly of section .text:')) -eq 0)
    Assert-That 'objdump: an arm64 mnemonic with a dot counts' ((Measure-ObjdumpInstructions @('    1040:' + "`t" + 'b.eq   1050 <_start+0x10>')) -eq 1)

    # Mach-O UUID
    $uuidA = [byte[]](16..31)
    $uuidB = [byte[]](32..47)
    $uuidAHex = '101112131415161718191a1b1c1d1e1f'
    $thin = Read-MachOUuids ([System.IO.MemoryStream]::new((New-MachOBytes $uuidA)))
    Assert-That 'Mach-O: thin UUID read' ($thin.Count -eq 1 -and $thin[0].Uuid -eq $uuidAHex)
    Assert-That 'Mach-O: UUID formatted like dwarfdump' ((Format-Uuid $uuidA) -eq '10111213-1415-1617-1819-1A1B1C1D1E1F')
    $arm = [uint32]0x0100000C; $intel = [uint32]0x01000007
    $fat = Read-MachOUuids ([System.IO.MemoryStream]::new((New-FatMachOBytes @(@{ CpuType = $arm; Uuid = $uuidA }, @{ CpuType = $intel; Uuid = $uuidB }))))
    Assert-That 'Mach-O: fat file gives one UUID per slice' ($fat.Count -eq 2 -and $fat[0].Uuid -eq $uuidAHex -and $fat[1].CpuType -eq $intel -and $fat[1].Uuid -eq (Format-HexBytes $uuidB))
    $noUuid = Read-MachOUuids ([System.IO.MemoryStream]::new((New-MachOBytes $null)))
    Assert-That 'Mach-O: an image with no LC_UUID reads as none' ($null -eq $noUuid[0].Uuid)
    Assert-Throws 'Mach-O: not a Mach-O file' { Read-MachOUuids ([System.IO.MemoryStream]::new([byte[]](1..200))) } 'not a Mach-O file'
    Assert-Throws 'Mach-O: too short' { Read-MachOUuids ([System.IO.MemoryStream]::new([byte[]](1..10))) } 'not a Mach-O file'
    $thinBytes = New-MachOBytes $uuidA
    $shortCommands = [byte[]]$thinBytes.Clone(); Put-Bytes $shortCommands 20 ([BitConverter]::GetBytes([uint32]0x400000))
    Assert-Throws 'Mach-O: load commands past the end of the file' { Read-MachOUuids ([System.IO.MemoryStream]::new($shortCommands)) } 'truncated Mach-O'
    $uuidChecks = { param($b, $s) try { Test-MachOUuidsEqual $b $s | Out-Null; $true } catch { $false } }
    $symbolThin = Read-MachOUuids ([System.IO.MemoryStream]::new((New-MachOBytes $uuidA)))
    $otherThin = Read-MachOUuids ([System.IO.MemoryStream]::new((New-MachOBytes $uuidB)))
    Assert-That 'Mach-O compare: equal UUIDs pass' (& $uuidChecks $thin $symbolThin)
    Assert-That 'Mach-O compare: another UUID fails' (-not (& $uuidChecks $thin $otherThin))
    Assert-Throws 'Mach-O compare: the UUID failure names the mismatch' { Test-MachOUuidsEqual $thin $otherThin | Out-Null } 'UUID mismatch for arm64'
    Assert-That 'Mach-O compare: a fat binary matches its fat dSYM' (& $uuidChecks $fat $fat)
    Assert-Throws 'Mach-O compare: a dSYM missing a slice fails' { Test-MachOUuidsEqual $fat $symbolThin | Out-Null } 'no x86_64 image'
    Assert-Throws 'Mach-O compare: a binary with no UUID fails' { Test-MachOUuidsEqual $noUuid $symbolThin | Out-Null } 'no LC_UUID'

    # otool instruction counting, over `otool -tv` layout
    $otoolGood = @('surl:', '(__TEXT,__text) section', '_main:') + @(0..11 | ForEach-Object { '{0:x16}{1}pushq{1}%rbp' -f (0x100003f50 + $_), "`t" })
    Assert-That 'otool: instruction lines counted, headers and labels not' ((Measure-OtoolInstructions $otoolGood) -eq 12)
    Assert-That 'otool: a header-only output has no instructions' ((Measure-OtoolInstructions @('surl:', '(__TEXT,__text) section')) -eq 0)

    # Missing symbol file, missing tool: each a distinct, named failure
    $work = Join-Path ([System.IO.Path]::GetTempPath()) "surl-native-symbols-$([Guid]::NewGuid().ToString('N'))"
    $null = New-Item -ItemType Directory $work
    try {
        $binaryFile = Join-Path $work 'surl'
        [System.IO.File]::WriteAllBytes($binaryFile, (New-ElfBytes $buildId 'surl.dbg'))
        Assert-Throws 'Linux: a binary with no .dbg names it' { Invoke-LinuxNativeSymbolChecks $binaryFile "$binaryFile.dbg" } 'no \.dbg beside the binary'
        Assert-Throws 'macOS: a binary with no .dSYM names it' { Invoke-MacOSNativeSymbolChecks $binaryFile "$binaryFile.dSYM" } 'no \.dSYM directory beside the binary'
        Assert-Throws 'Linux: a missing binary is named' { Invoke-LinuxNativeSymbolChecks (Join-Path $work 'absent') "$binaryFile.dbg" } 'binary not found'
        $dwarf = Join-Path $work 'surl.dSYM/Contents/Resources/DWARF'
        $null = New-Item -ItemType Directory $dwarf
        Assert-Throws 'macOS: a .dSYM with no DWARF file fails' { Find-DsymDwarfFile (Join-Path $work 'surl.dSYM') 'surl' } 'holds no file named surl'
        [System.IO.File]::WriteAllBytes((Join-Path $dwarf 'surl'), (New-MachOBytes $uuidA))
        Assert-That 'macOS: the DWARF file is found by the binary name' ((Find-DsymDwarfFile (Join-Path $work 'surl.dSYM') 'surl') -eq (Join-Path $dwarf 'surl'))
        Remove-Item (Join-Path $dwarf 'surl')
        [System.IO.File]::WriteAllBytes((Join-Path $dwarf 'surl-renamed'), (New-MachOBytes $uuidA))
        Assert-That 'macOS: a single DWARF file is used whatever its name' ((Find-DsymDwarfFile (Join-Path $work 'surl.dSYM') 'surl') -eq (Join-Path $dwarf 'surl-renamed'))
    } finally { Remove-Item -LiteralPath $work -Recurse -Force }
    Assert-Throws 'a missing tool is named' { Find-RequiredTool 'surl-no-such-tool-exists' } 'surl-no-such-tool-exists not found on PATH'

    if (-not $SkipDisassembly) {
        # Live: this platform's disassembler must be findable, otherwise the self-test says so rather than skipping.
        $disassembler = switch (Get-NativeSymbolsPlatform) { 'windows' { 'dumpbin' } 'linux' { 'objdump' } 'macos' { 'otool' } default { $null } }
        if ($disassembler) {
            try { $path = if ($disassembler -eq 'dumpbin') { Find-Dumpbin } else { Find-RequiredTool $disassembler }; Assert-That "$disassembler found ($path)" $true }
            catch { Assert-That "$disassembler found ($($_.Exception.Message))" $false }
        }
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
        if (-not $SymbolFile) { $SymbolFile = Get-DefaultSymbolFile $Binary }
        Invoke-NativeSymbolChecks $Binary $SymbolFile
        Write-Output 'native symbols ok'
    }
    exit 0
} catch {
    Write-Output "FAIL $($_.Exception.Message)"
    exit 1
}
