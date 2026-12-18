<#
.SYNOPSIS
    Checks that Surl's NuGet packages carry working Source Link and repository metadata
    (ADR-0229, decision 3: "Source Link works").

.DESCRIPTION
    Fails on the first check that fails, naming it, and exits 1; exits 0 when every check
    passes, after printing one "ok <package id>" line per package. It reads the packages with
    System.IO.Compression and the portable PDBs with System.Reflection.Metadata, so it needs
    nothing but PowerShell 7 and git.

    For each of Surly.Surl.Api, Surly.Surl.Console and Surly.Surl.Mcp, version -Version, in
    -PackageDirectory:

      1. The .nupkg's .nuspec has <repository type="git"
         url="https://github.com/StewartScottRogers/Surl[.git]" commit="<Commit>">.
      2. The .snupkg holds at least one PDB whose file name starts with "Surl".
      3. Each such PDB has exactly one Source Link record (custom debug information
         CC110556-A091-4D38-9FEC-25AB9A351A6A) whose JSON has a "documents" object, every
         value of which is https://raw.githubusercontent.com/StewartScottRogers/Surl/<Commit>/*.
      4. Every document of the PDB is matched by a pattern of that map, except a document
         whose source is embedded in the PDB (a generated file from obj/).

    -FetchOne adds a fifth check, off by default: it downloads one mapped source file of
    Surl.Api.pdb (the first matched document that is not embedded) from raw.githubusercontent.com
    and compares its hash, computed with the algorithm the PDB names, with the PDB's document
    checksum. It needs -Commit to exist on GitHub, so use it for a pushed commit.

    -SelfTest runs the same checks over in-memory fixtures, PDBs built with
    System.Reflection.Metadata included, and proves the negatives (wrong commit, no Source Link,
    unmapped document, changed hash) without packing anything.

.PARAMETER PackageDirectory
    The directory holding the .nupkg and .snupkg files.

.PARAMETER Version
    The package version, as passed to dotnet pack -p:Version.

.PARAMETER Commit
    The full commit hash the packages were built from. Defaults to git rev-parse HEAD.

.PARAMETER FetchOne
    Also download one mapped source file and compare its hash with the PDB's.

.PARAMETER SelfTest
    Run the in-memory fixtures only.

.EXAMPLE
    ./Test-SourceLinkInPackages.ps1 -PackageDirectory nupkg -Version 0.4.0-preview.26 -Commit $env:GITHUB_SHA
#>
[CmdletBinding()]
param(
    [string] $PackageDirectory,
    [string] $Version,
    [string] $Commit,
    [switch] $FetchOne,
    [switch] $SelfTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.Reflection.Metadata
Add-Type -AssemblyName System.Collections.Immutable

$RepositoryUrl = 'https://github.com/StewartScottRogers/Surl'
$RawUrlPrefix = 'https://raw.githubusercontent.com/StewartScottRogers/Surl/'
$PackageIds = @('Surly.Surl.Api', 'Surly.Surl.Console', 'Surly.Surl.Mcp')
$SourceLinkKind = [guid]'CC110556-A091-4D38-9FEC-25AB9A351A6A'
$EmbeddedSourceKind = [guid]'0E8A571B-6926-466E-B4AD-8AB04611F5FE'
$Sha1Algorithm = [guid]'FF1816EC-AA5E-4D10-87F7-6F4963833460'
$Sha256Algorithm = [guid]'8829D00F-11B8-4213-878B-770E8597AC16'

function Stop-WithFailure([string] $Message) {
    throw [System.InvalidOperationException]::new($Message)
}

# --- pure checks over strings -------------------------------------------------------------

function Get-RepositoryProblem([string] $NuspecXml, [string] $ExpectedCommit) {
    $nuspec = [xml] $NuspecXml
    $repository = $nuspec.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='repository']")
    if ($null -eq $repository) { return 'the .nuspec has no <repository> element' }
    if ($repository.GetAttribute("type") -ne 'git') { return "the .nuspec <repository> type is '$($repository.GetAttribute("type"))', not 'git'" }
    if ($repository.GetAttribute("url") -ne $RepositoryUrl -and $repository.GetAttribute("url") -ne "$RepositoryUrl.git") {
        return "the .nuspec <repository> url is '$($repository.GetAttribute("url"))', not $RepositoryUrl"
    }
    if ($repository.GetAttribute("commit") -ne $ExpectedCommit) {
        return "the .nuspec <repository> commit is '$($repository.GetAttribute("commit"))', not $ExpectedCommit"
    }
    return $null
}

function Get-SourceLinkMapProblem([string] $Json, [string] $ExpectedCommit) {
    try { $map = ConvertFrom-Json -InputObject $Json -AsHashtable } catch { return 'the Source Link record is not valid JSON' }
    if ($map -isnot [hashtable] -or -not $map.ContainsKey('documents') -or $map['documents'] -isnot [hashtable]) {
        return 'the Source Link JSON has no "documents" object'
    }
    if ($map['documents'].Count -eq 0) { return 'the Source Link "documents" object is empty' }
    $expectedValue = "$RawUrlPrefix$ExpectedCommit/*"
    foreach ($pattern in $map['documents'].Keys) {
        if ($map['documents'][$pattern] -cne $expectedValue) {
            return "the Source Link pattern '$pattern' maps to '$($map['documents'][$pattern])', not $expectedValue"
        }
    }
    return $null
}

# Returns the mapped URL for a document path, or $null when no pattern matches it.
function Resolve-SourceLinkUrl([hashtable] $Documents, [string] $DocumentPath) {
    foreach ($pattern in $Documents.Keys) {
        if ($pattern.EndsWith('*')) {
            $prefix = $pattern.Substring(0, $pattern.Length - 1)
            if ($DocumentPath.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                $rest = $DocumentPath.Substring($prefix.Length).Replace('\', '/')
                return ([string] $Documents[$pattern]).Replace('*', $rest)
            }
        } elseif ($DocumentPath.Equals($pattern, [System.StringComparison]::OrdinalIgnoreCase)) {
            return [string] $Documents[$pattern]
        }
    }
    return $null
}

# --- reading a portable PDB ---------------------------------------------------------------

# Returns SourceLinkJson (an array, one entry per record) and Documents (name, hash, algorithm, embedded).
function Read-PdbFacts([byte[]] $PdbBytes) {
    $stream = [System.IO.MemoryStream]::new($PdbBytes)
    $provider = [System.Reflection.Metadata.MetadataReaderProvider]::FromPortablePdbStream($stream)
    try {
        $reader = $provider.GetMetadataReader()
        $sourceLinkJson = [System.Collections.Generic.List[string]]::new()
        $embeddedRows = [System.Collections.Generic.HashSet[int]]::new()
        foreach ($handle in $reader.CustomDebugInformation) {
            $info = $reader.GetCustomDebugInformation($handle)
            $kind = $reader.GetGuid($info.Kind)
            if ($kind -eq $SourceLinkKind) {
                $sourceLinkJson.Add([System.Text.Encoding]::UTF8.GetString($reader.GetBlobBytes($info.Value)))
            } elseif ($kind -eq $EmbeddedSourceKind) {
                [void] $embeddedRows.Add([System.Reflection.Metadata.Ecma335.MetadataTokens]::GetRowNumber($info.Parent))
            }
        }
        $documents = [System.Collections.Generic.List[object]]::new()
        foreach ($handle in $reader.Documents) {
            $document = $reader.GetDocument($handle)
            $row = [System.Reflection.Metadata.Ecma335.MetadataTokens]::GetRowNumber([System.Reflection.Metadata.EntityHandle] $handle)
            $documents.Add([pscustomobject] @{
                Name      = $reader.GetString($document.Name)
                Hash      = [System.Convert]::ToHexString($reader.GetBlobBytes($document.Hash))
                Algorithm = $reader.GetGuid($document.HashAlgorithm)
                Embedded  = $embeddedRows.Contains($row)
            })
        }
        return [pscustomobject] @{ SourceLinkJson = $sourceLinkJson.ToArray(); Documents = $documents.ToArray() }
    } finally {
        $provider.Dispose()
    }
}

function Get-PdbProblem($Facts, [string] $ExpectedCommit) {
    if ($Facts.SourceLinkJson.Count -eq 0) { return 'the PDB has no Source Link record' }
    if ($Facts.SourceLinkJson.Count -ne 1) { return "the PDB has $($Facts.SourceLinkJson.Count) Source Link records, not exactly one" }
    $mapProblem = Get-SourceLinkMapProblem $Facts.SourceLinkJson[0] $ExpectedCommit
    if ($mapProblem) { return $mapProblem }
    $documents = (ConvertFrom-Json -InputObject $Facts.SourceLinkJson[0] -AsHashtable)['documents']
    foreach ($document in $Facts.Documents) {
        if (-not $document.Embedded -and $null -eq (Resolve-SourceLinkUrl $documents $document.Name)) {
            return "the document '$($document.Name)' is matched by no Source Link pattern and is not embedded"
        }
    }
    return $null
}

function Get-HashOfBytes([byte[]] $Bytes, [guid] $Algorithm) {
    if ($Algorithm -eq $Sha256Algorithm) { return [System.Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($Bytes)) }
    if ($Algorithm -eq $Sha1Algorithm) { return [System.Convert]::ToHexString([System.Security.Cryptography.SHA1]::HashData($Bytes)) }
    Stop-WithFailure "the PDB's document hash algorithm $Algorithm is neither SHA-256 nor SHA-1"
}

# The optional fetch: the first matched, non-embedded document, downloaded and compared.
function Get-FetchProblem($Facts, [scriptblock] $Download) {
    $documents = (ConvertFrom-Json -InputObject $Facts.SourceLinkJson[0] -AsHashtable)['documents']
    foreach ($document in $Facts.Documents) {
        if ($document.Embedded -or $document.Hash.Length -eq 0) { continue }
        $url = Resolve-SourceLinkUrl $documents $document.Name
        if ($null -eq $url) { continue }
        $bytes = & $Download $url
        $actual = Get-HashOfBytes $bytes $document.Algorithm
        if ($actual -ne $document.Hash) {
            # A Windows checkout with core.autocrlf compiles CRLF bytes while GitHub serves LF: accept
            # the same file with its line ends converted, never a different file.
            $text = [System.Text.Encoding]::UTF8.GetString($bytes).Replace("`r`n", "`n").Replace("`n", "`r`n")
            if ((Get-HashOfBytes ([System.Text.Encoding]::UTF8.GetBytes($text)) $document.Algorithm) -eq $document.Hash) { $actual = $document.Hash }
        }
        if ($actual -ne $document.Hash) { return "the downloaded $url hashes to $actual, but the PDB records $($document.Hash)" }
        Write-Host "ok fetched $url ($($bytes.Length) bytes) matches the PDB's checksum"
        return $null
    }
    return 'the PDB has no matched, non-embedded document to fetch'
}

# --- packages -----------------------------------------------------------------------------

function Read-ZipEntryBytes($Entry) {
    $stream = $Entry.Open()
    try {
        $memory = [System.IO.MemoryStream]::new()
        $stream.CopyTo($memory)
        return , $memory.ToArray()
    } finally { $stream.Dispose() }
}

function Test-Package([string] $Id, [string] $ExpectedCommit, [bool] $Fetch) {
    $nupkgPath = Join-Path $PackageDirectory "$Id.$Version.nupkg"
    $snupkgPath = Join-Path $PackageDirectory "$Id.$Version.snupkg"
    foreach ($path in @($nupkgPath, $snupkgPath)) {
        if (-not (Test-Path -LiteralPath $path)) { Stop-WithFailure "$Id : $path does not exist" }
    }

    $nupkg = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $nupkgPath).Path)
    try {
        $nuspecEntry = @($nupkg.Entries | Where-Object { $_.FullName -notmatch '/' -and $_.FullName.EndsWith('.nuspec') })
        if ($nuspecEntry.Count -ne 1) { Stop-WithFailure "$Id : the .nupkg holds $($nuspecEntry.Count) root .nuspec files, not one" }
        $nuspecXml = [System.Text.Encoding]::UTF8.GetString((Read-ZipEntryBytes $nuspecEntry[0])).TrimStart([char] 0xFEFF)
    } finally { $nupkg.Dispose() }
    $repositoryProblem = Get-RepositoryProblem $nuspecXml $ExpectedCommit
    if ($repositoryProblem) { Stop-WithFailure "$Id : $repositoryProblem" }

    $snupkg = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $snupkgPath).Path)
    try {
        $pdbEntries = @($snupkg.Entries | Where-Object { $_.FullName.EndsWith('.pdb') -and [System.IO.Path]::GetFileName($_.FullName).StartsWith('Surl') })
        if ($pdbEntries.Count -eq 0) { Stop-WithFailure "$Id : the .snupkg holds no Surl PDB" }
        foreach ($entry in $pdbEntries) {
            $facts = Read-PdbFacts (Read-ZipEntryBytes $entry)
            $problem = Get-PdbProblem $facts $ExpectedCommit
            if ($problem) { Stop-WithFailure "$Id : $($entry.FullName): $problem" }
            if ($Fetch -and $Id -eq 'Surly.Surl.Api' -and [System.IO.Path]::GetFileName($entry.FullName) -eq 'Surl.Api.pdb') {
                $fetchProblem = Get-FetchProblem $facts { param($url) $client = [System.Net.Http.HttpClient]::new(); try { $client.GetByteArrayAsync($url).GetAwaiter().GetResult() } finally { $client.Dispose() } }
                if ($fetchProblem) { Stop-WithFailure "$Id : $($entry.FullName): $fetchProblem" }
            }
        }
        Write-Host "ok $Id $Version ($($pdbEntries.Count) PDBs, commit $ExpectedCommit)"
    } finally { $snupkg.Dispose() }
}

# --- self test ----------------------------------------------------------------------------

function New-FixturePdb([string[]] $DocumentNames, [string] $SourceLinkJson, [string] $EmbeddedDocumentName, [byte[]] $DocumentHash) {
    $metadata = [System.Reflection.Metadata.Ecma335.MetadataBuilder]::new()
    $empty = [System.Reflection.Metadata.BlobHandle]::new()
    $documentHandles = @{}
    foreach ($name in $DocumentNames) {
        $documentHandles[$name] = $metadata.AddDocument(
            $metadata.GetOrAddDocumentName($name),
            $metadata.GetOrAddGuid($Sha256Algorithm),
            $metadata.GetOrAddBlob($DocumentHash),
            $metadata.GetOrAddGuid([guid]::NewGuid()))
    }
    if ($SourceLinkJson) {
        [void] $metadata.AddCustomDebugInformation(
            [System.Reflection.Metadata.Ecma335.MetadataTokens]::EntityHandle([System.Reflection.Metadata.Ecma335.TableIndex]::Module, 1),
            $metadata.GetOrAddGuid($SourceLinkKind),
            $metadata.GetOrAddBlob([System.Text.Encoding]::UTF8.GetBytes($SourceLinkJson)))
    }
    if ($EmbeddedDocumentName) {
        [void] $metadata.AddCustomDebugInformation(
            $documentHandles[$EmbeddedDocumentName],
            $metadata.GetOrAddGuid($EmbeddedSourceKind),
            $metadata.GetOrAddBlob([byte[]] @(0, 0, 0, 0)))
    }
    $rowCounts = [System.Collections.Immutable.ImmutableArray]::CreateRange([int[]] (New-Object 'int[]' 64))
    $builder = [System.Reflection.Metadata.Ecma335.PortablePdbBuilder]::new($metadata, $rowCounts, [System.Reflection.Metadata.MethodDefinitionHandle]::new())
    $blob = [System.Reflection.Metadata.BlobBuilder]::new()
    [void] $builder.Serialize($blob)
    return , $blob.ToArray()
}

function Invoke-SelfTest {
    $sha = 'a' * 40
    $other = 'b' * 40
    $ok = "$RawUrlPrefix$sha/*"
    $failures = [System.Collections.Generic.List[string]]::new()
    function Assert-Equal($Name, $Expected, $Actual) {
        if ($Expected -ne $Actual) { $failures.Add("$Name : expected [$Expected], got [$Actual]") } else { Write-Host "ok selftest $Name" }
    }
    function Assert-Like($Name, $Pattern, $Actual) {
        if ($null -eq $Actual -or $Actual -notlike $Pattern) { $failures.Add("$Name : expected like [$Pattern], got [$Actual]") } else { Write-Host "ok selftest $Name -> $Actual" }
    }

    $nuspec = { param($type, $url, $commit) "<package><metadata><repository type=`"$type`" url=`"$url`" commit=`"$commit`" /></metadata></package>" }
    Assert-Equal 'nuspec good' $null (Get-RepositoryProblem (& $nuspec 'git' $RepositoryUrl $sha) $sha)
    Assert-Equal 'nuspec good, .git url' $null (Get-RepositoryProblem (& $nuspec 'git' "$RepositoryUrl.git" $sha) $sha)
    Assert-Like 'nuspec wrong commit' "*commit is '$other'*" (Get-RepositoryProblem (& $nuspec 'git' $RepositoryUrl $other) $sha)
    Assert-Like 'nuspec wrong type' "*not 'git'*" (Get-RepositoryProblem (& $nuspec 'svn' $RepositoryUrl $sha) $sha)
    Assert-Like 'nuspec wrong url' '*url is*' (Get-RepositoryProblem (& $nuspec 'git' 'https://github.com/x/y' $sha) $sha)
    Assert-Like 'nuspec no repository (PublishRepositoryUrl=false)' '*no <repository>*' (Get-RepositoryProblem '<package><metadata><id>x</id></metadata></package>' $sha)

    $map = { param($value) "{`"documents`":{`"/_/*`":`"$value`"}}" }
    Assert-Equal 'map good' $null (Get-SourceLinkMapProblem (& $map $ok) $sha)
    Assert-Like 'map wrong commit' '*maps to*' (Get-SourceLinkMapProblem (& $map "$RawUrlPrefix$other/*") $sha)
    Assert-Like 'map other host' '*maps to*' (Get-SourceLinkMapProblem (& $map "https://example.com/$sha/*") $sha)
    Assert-Like 'map not json' '*not valid JSON*' (Get-SourceLinkMapProblem 'nope' $sha)
    Assert-Like 'map no documents' '*no "documents"*' (Get-SourceLinkMapProblem '{"x":1}' $sha)
    Assert-Like 'map empty documents' '*empty*' (Get-SourceLinkMapProblem '{"documents":{}}' $sha)

    $documents = @{ '/_/*' = $ok }
    Assert-Equal 'resolve wildcard' "$RawUrlPrefix$sha/Core/A.cs" (Resolve-SourceLinkUrl $documents '/_/Core/A.cs')
    Assert-Equal 'resolve windows separators' "$RawUrlPrefix$sha/Core/A.cs" (Resolve-SourceLinkUrl @{ 'C:\r\*' = $ok } 'C:\r\Core\A.cs')
    Assert-Equal 'resolve unmapped' $null (Resolve-SourceLinkUrl $documents '/other/A.cs')

    $hash = [System.Security.Cryptography.SHA256]::HashData([System.Text.Encoding]::UTF8.GetBytes('class A {}'))
    $goodJson = & $map $ok
    $goodFacts = Read-PdbFacts (New-FixturePdb @('/_/Core/A.cs') $goodJson $null $hash)
    Assert-Equal 'pdb read: one document' 1 $goodFacts.Documents.Count
    Assert-Equal 'pdb read: document name' '/_/Core/A.cs' $goodFacts.Documents[0].Name
    Assert-Equal 'pdb good' $null (Get-PdbProblem $goodFacts $sha)
    Assert-Like 'pdb wrong commit' '*maps to*' (Get-PdbProblem $goodFacts $other)
    Assert-Like 'pdb without Source Link' '*no Source Link record*' (Get-PdbProblem (Read-PdbFacts (New-FixturePdb @('/_/Core/A.cs') $null $null $hash)) $sha)
    Assert-Like 'pdb unmapped document' "*'obj/B.cs' is matched by no*" (Get-PdbProblem (Read-PdbFacts (New-FixturePdb @('/_/Core/A.cs', 'obj/B.cs') $goodJson $null $hash)) $sha)
    Assert-Equal 'pdb unmapped but embedded document' $null (Get-PdbProblem (Read-PdbFacts (New-FixturePdb @('/_/Core/A.cs', 'obj/B.cs') $goodJson 'obj/B.cs' $hash)) $sha)

    $serve = { param($content) { param($url) [System.Text.Encoding]::UTF8.GetBytes($content) }.GetNewClosure() }
    Assert-Equal 'fetch matching hash' $null (Get-FetchProblem $goodFacts (& $serve 'class A {}'))
    Assert-Like 'fetch changed hash' '*the PDB records*' (Get-FetchProblem $goodFacts (& $serve 'class A { }'))

    if ($failures.Count -gt 0) { $failures | ForEach-Object { Write-Host "FAIL $_" }; Stop-WithFailure "$($failures.Count) self-test case(s) failed" }
    Write-Host 'ok selftest passed'
}

# --- main ---------------------------------------------------------------------------------

try {
    if ($SelfTest) {
        Invoke-SelfTest
        exit 0
    }
    if (-not $PackageDirectory -or -not $Version) { Stop-WithFailure 'give -PackageDirectory and -Version (or -SelfTest)' }
    if (-not $Commit) {
        $Commit = (& git rev-parse HEAD).Trim()
        if ($LASTEXITCODE -ne 0 -or -not $Commit) { Stop-WithFailure 'git rev-parse HEAD failed; pass -Commit' }
    }
    foreach ($id in $PackageIds) { Test-Package $id $Commit $FetchOne.IsPresent }
    Write-Host 'SOURCE LINK PASSED'
    exit 0
} catch {
    Write-Host "FAILED: $($_.Exception.Message)"
    exit 1
}
