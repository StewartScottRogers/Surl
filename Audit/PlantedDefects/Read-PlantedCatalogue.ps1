<#
.SYNOPSIS
    Prints the planted-defect catalogue, decoded from Catalogue.md.b64, for the audit-seeder.

.DESCRIPTION
    ADR-0243. The catalogue is stored base64-encoded so that which defects exist and how they are
    planted never shows up in a search of the repository. That hides it from a search, not from a
    reader: only the audit-seeder agent is meant to decode it.

    -Encode does the reverse, for whoever edits the catalogue: it reads a Markdown file and
    rewrites Catalogue.md.b64 from it. Edit a decoded copy outside the repository, encode it, and
    never commit it decoded.

    Keep this file ASCII only.

.PARAMETER Encode
    A decoded Markdown catalogue (UTF-8) to encode into Catalogue.md.b64.

.EXAMPLE
    powershell -NoProfile -File Audit/PlantedDefects/Read-PlantedCatalogue.ps1
#>
[CmdletBinding()]
param([string] $Encode)

$ErrorActionPreference = 'Stop'
$encoded = Join-Path $PSScriptRoot 'Catalogue.md.b64'

if ($Encode) {
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Encode).ProviderPath)
    [IO.File]::WriteAllText($encoded, [Convert]::ToBase64String($bytes, 'InsertLineBreaks') + "`n")
    Write-Output "Encoded $($bytes.Length) bytes into $encoded"
    exit 0
}

$text = [IO.File]::ReadAllText($encoded) -replace '\s', ''
[Console]::Out.Write([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($text)))
