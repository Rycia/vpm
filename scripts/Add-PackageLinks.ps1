#requires -Version 7.0
<#
.SYNOPSIS
Append public product pages. Shared exact links synchronize product records.
.EXAMPLE
./scripts/Add-PackageLinks.ps1 -Package 'D:\Downloads\Item.unitypackage' -Url 'https://jinxxy.com/shop/item','https://shop.gumroad.com/l/item'
.DESCRIPTION
Use the original distributable file. Exclude personalized copies and private links.
Review git diff -- database before publishing. No package rebuild is needed.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string[]]$Package,
    [Parameter(Mandatory)][string[]]$Url
)
$ErrorActionPreference = 'Stop'
$directory = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../database')).Path
$patterns = @(
    'furality\.online/accounts',
    'www\.vrcarena\.com/assets/[\w.-]+',
    'kayceecore\.com/b/[a-zA-Z0-9_-]{1,80}',
    'allvrc\.com/products/[\w.-]+',
    'nexyy\.com/[\w.-]+/[\w.-]+',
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
$changed = @{}
$values = @($Url | ForEach-Object { $_.Trim().TrimEnd('/') })
$family = @($hashes | Sort-Object -Unique)
if ($family.Count -gt 1 -and !@($values | Where-Object { $_ -ne 'https://furality.online/accounts' }).Count) {
    throw 'Add shared portal entries one package at a time to keep distinct products separate.'
}
do {
    $previous = $family.Count
    foreach ($key in $family) { if ($rows.ContainsKey($key)) { $values += $rows[$key].links } }
    $values = @($values | Sort-Object -Unique -CaseSensitive)
    foreach ($key in $rows.Keys) {
        if ($key -notin $family -and @($rows[$key].links | Where-Object { $_ -cne 'https://furality.online/accounts' -and $_ -cin $values }).Count) { $family += $key }
    }
} while ($family.Count -gt $previous)
if (@($values | Sort-Object -Unique).Count -ne $values.Count) { throw 'Check differently cased URLs.' }
if (!$values.Count -or $values.Count -gt 12) { throw 'Supply 1 to 12 verified public purchase pages.' }
foreach ($link in $values) {
    if ($link -cnotmatch $public -or $link -cmatch '[^a-zA-Z0-9:/_.-]' -or $link.Length -gt 1024 -or
        ([uri]$link).AbsoluteUri -cne $link) { throw 'Use a supported canonical HTTPS product page without query strings or fragments.' }
}
foreach ($key in $family) {
    $row = [ordered]@{ links = $values }
    $json = ConvertTo-Json -InputObject $row -Compress
    if ($json -cne (ConvertTo-Json -InputObject $rows[$key] -Compress)) { $changed[$key] = $json }
    $rows[$key] = $row
}
if (!$changed.Count) { Write-Output 'No changes.'; return }
$prefixes = @($rows.Keys | ForEach-Object { $_.Substring(0,12) } | Sort-Object -Unique)
if ($prefixes.Count * 13 -gt 1MB) { throw 'Index exceeds the Toolbox limit.' }
if ($PSCmdlet.ShouldProcess($directory,"Write $($changed.Count) records")) {
    foreach ($key in $changed.Keys) {
        [IO.File]::WriteAllText((Join-Path $directory "$key.json"),$changed[$key]+[char]10)
    }
    Write-Output "Saved $($changed.Count) records. Review database before publishing."
}
