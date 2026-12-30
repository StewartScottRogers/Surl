# Writes the data behind the task board's "NuGet packages shipped per day" chart: every listed version of every package on
# nuget.org whose id is -IdPrefix or starts with it and a dot, counted by the day it was published, in Arizona time.
#   {"schema":1,"days":{"2026-12-29":{"1.0.0":3}}}
# Usage: pwsh -NoProfile -File Export-ShippedPackages.ps1 -OutputPath packages.json
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputPath,
    [string[]]$IdPrefix = @('Surly.Surl')
)
$ErrorActionPreference = 'Stop'

function Get-NuGetJson([string]$Url) { Invoke-RestMethod -Uri $Url -MaximumRetryCount 3 -RetryIntervalSec 5 }

$index = Get-NuGetJson 'https://api.nuget.org/v3/index.json'
$search = ($index.resources | Where-Object '@type' -eq 'SearchQueryService' | Select-Object -First 1).'@id'
$registration = ($index.resources | Where-Object '@type' -eq 'RegistrationsBaseUrl/3.6.0' | Select-Object -First 1).'@id'

$ids = foreach ($prefix in $IdPrefix) {
    (Get-NuGetJson "${search}?q=$prefix&prerelease=true&semVerLevel=2.0.0&take=1000").data.id |
        Where-Object { $_ -eq $prefix -or $_.StartsWith("$prefix.", [StringComparison]::OrdinalIgnoreCase) }
}
$ids = @($ids | Sort-Object -Unique)
if (-not $ids) { throw "nuget.org lists no package starting with $($IdPrefix -join ', ')." }

$days = [ordered]@{}
$published = foreach ($id in $ids) {
    foreach ($page in (Get-NuGetJson "$registration$($id.ToLowerInvariant())/index.json").items) {
        # A package with many versions keeps each page of them in a file of its own.
        $leaves = if ($page.items) { $page.items } else { (Get-NuGetJson $page.'@id').items }
        foreach ($leaf in $leaves) {
            $entry = $leaf.catalogEntry
            $when = ([DateTimeOffset]$entry.published).ToOffset([TimeSpan]::FromHours(-7))
            # nuget.org dates an unlisted version 1900.
            if ($when.Year -gt 2000) { [pscustomobject]@{ Day = $when.ToString('yyyy-MM-dd'); Version = [string]$entry.version } }
        }
    }
}
foreach ($day in $published | Group-Object Day | Sort-Object Name) {
    $versions = [ordered]@{}
    foreach ($version in $day.Group | Group-Object Version | Sort-Object Name) { $versions[$version.Name] = $version.Count }
    $days[$day.Name] = $versions
}
$json = [ordered]@{ schema = 1; days = $days } | ConvertTo-Json -Depth 4 -Compress
[IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath), "$json`n")
