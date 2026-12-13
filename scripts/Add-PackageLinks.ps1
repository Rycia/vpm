#requires -Version 7.0
<#
.SYNOPSIS
Append public product pages. Use -LinkVersions only for releases of the same product.
.EXAMPLE
./scripts/Add-PackageLinks.ps1 -Package 'D:\Downloads\Item.unitypackage' -Url 'https://jinxxy.com/shop/item','https://shop.gumroad.com/l/item'
.EXAMPLE
./scripts/Add-PackageLinks.ps1 -Package 'D:\Item-v2.unitypackage' -LinkVersions -LinkedHash $previousHash
.DESCRIPTION
Use the original distributable file. Exclude personalized copies and private links.
Review git diff -- docs/package-links before publishing. No package rebuild is needed.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string[]]$Package,
    [string[]]$Url = @(),
    [switch]$LinkVersions,
    [string[]]$LinkedHash = @()
)
$ErrorActionPreference = 'Stop'
$directory = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../docs/package-links')).Path
if ($LinkedHash.Count -and !$LinkVersions) { throw 'Use -LinkVersions with -LinkedHash.' }
$patterns = @(
    'www\.vrcarena\.com/assets/[\w.-]+',
    'github\.com/[\w.-]+/[\w.-]+',
    'jinxxy\.com/[\w.-]+/[\w.-]+',
    'rycia-soulblight\.net/shop/[\w-]+',
    'www\.artbyneffertity\.com/store/(vr/)?[\w.-]+',
    'booth\.pm/items/[0-9]{1,18}',
    '([\w-]+\.)?gumroad\.com/l/[\w.-]+',
    'gum\.co/[\w.-]+',
    '[\w-]+\.itch\.io/[\w.-]+'
)
$public = '^https://(' + ($patterns -join '|') + ')$'
$hashes = foreach ($item in $Package) {
    $file = Get-Item -LiteralPath $item
    if ($file.Extension -ne '.unitypackage' -or !$file.Length) { throw 'Select a nonempty .unitypackage file.' }
    (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$rows = @{}
foreach ($file in Get-ChildItem -LiteralPath $directory -File -Filter '*.json') {
    if ($file.BaseName -cnotmatch '^[a-f0-9]{64}$') { throw 'Invalid hash filename.' }
    $rows[$file.BaseName] = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -AsHashtable
}
foreach ($hash in $LinkedHash) {
    if ($hash -cnotmatch '^[a-f0-9]{64}$' -or !$rows.ContainsKey($hash)) { throw 'Supply an existing lowercase SHA-256 value.' }
}
$changed = @{}
foreach ($hash in $hashes) {
    $members = @($hash)
    if ($LinkVersions) { $members = @($hashes) + $LinkedHash }
    # Each member points to every other version. Updating one must keep the whole group in sync.
    $family = @($members + @(foreach ($key in $members) { $rows[$key].linkedHashes }) | Where-Object { $_ } | Sort-Object -Unique)
    if ($family.Count -gt 129) { throw 'Too many linked versions.' }
    $values = @($Url | ForEach-Object { $_.Trim().TrimEnd('/') })
    foreach ($key in $family) {
        if ($key -cnotmatch '^[a-f0-9]{64}$') { throw 'Invalid linked hash.' }
        if ($rows.ContainsKey($key)) { $values += $rows[$key].links }
    }
    $values = @($values | Sort-Object -Unique)
    if (!$values.Count -or $values.Count -gt 12) { throw 'Supply 1 to 12 verified public purchase pages.' }
    foreach ($link in $values) {
        if ($link -cnotmatch $public -or $link -cmatch '[^a-zA-Z0-9:/_.-]' -or $link.Length -gt 1024 -or
            ([uri]$link).AbsoluteUri -cne $link) { throw 'Use a supported canonical HTTPS product page without query strings or fragments.' }
    }
    foreach ($key in $family) {
        $row = [ordered]@{ links = $values; linkedHashes = @($family | Where-Object { $_ -ne $key }) }
        $json = ConvertTo-Json -InputObject $row -Compress
        if ($json -cne (ConvertTo-Json -InputObject $rows[$key] -Compress)) { $changed[$key] = $json }
        $rows[$key] = $row
    }
    if ($LinkVersions) { break }
}
if (!$changed.Count) { Write-Output 'No changes.'; return }
$prefixes = @($rows.Keys | ForEach-Object { $_.Substring(0,12) } | Sort-Object -Unique)
if ($prefixes.Count * 13 -gt 1MB) { throw 'Index exceeds the Toolbox limit.' }
if ($PSCmdlet.ShouldProcess($directory,"Write $($changed.Count) records and refresh the prefix list")) {
    foreach ($key in $changed.Keys) {
        [IO.File]::WriteAllText((Join-Path $directory "$key.json"),$changed[$key]+[char]10)
    }
    [IO.File]::WriteAllText((Join-Path $directory 'prefixes.txt'),($prefixes -join [char]10)+[char]10)
    Write-Output "Saved $($changed.Count) records. Review docs/package-links before publishing."
}
