#requires -Version 7.0
<#
.SYNOPSIS
Append verified public purchase pages to the Toolbox directory in this checkout.
.EXAMPLE
./scripts/Add-PackageLinks.ps1 -Package 'D:\Downloads\Item.unitypackage' -Url 'https://jinxxy.com/shop/item','https://shop.gumroad.com/l/item'
.DESCRIPTION
Use the original distributable file. Exclude personalized copies and private links.
Review git diff -- docs/package-links.json before publishing. No package rebuild is needed.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string[]]$Package,
    [Parameter(Mandatory)][string[]]$Url
)
$ErrorActionPreference = 'Stop'
$path = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../docs/package-links.json')).Path
$original = [IO.File]::ReadAllText($path)
$rows = $original | ConvertFrom-Json -AsHashtable
$patterns = @(
    'jinxxy\.com/[\w.-]+/[\w.-]+',
    'rycia-soulblight\.net/shop/[\w-]+',
    'www\.artbyneffertity\.com/store/(vr/)?[\w.-]+',
    'booth\.pm/items/[0-9]{1,18}',
    '([\w-]+\.)?gumroad\.com/l/[\w.-]+',
    'gum\.co/[\w.-]+',
    '[\w-]+\.itch\.io/[\w.-]+'
)
$public = '^https://(' + ($patterns -join '|') + ')$'
foreach ($item in $Package) {
    $file = Get-Item -LiteralPath $item
    if ($file.Extension -ne '.unitypackage' -or !$file.Length) { throw 'Select a nonempty .unitypackage file.' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $values = @($rows[$hash]) + @($Url | ForEach-Object { $_.Trim().TrimEnd('/') })
    $rows[$hash] = @($values | Where-Object { $_ } | Sort-Object -Unique)
}
$keys = [string[]]$rows.Keys
[Array]::Sort($keys, [StringComparer]::Ordinal)
$lines = foreach ($key in $keys) {
    $values = @($rows[$key])
    if ($key -cnotmatch '^[a-f0-9]{64}$' -or !$values.Count -or $values.Count -gt 12) { throw 'Invalid SHA-256 key or URL count.' }
    foreach ($link in $values) {
        if ($link -cnotmatch $public -or $link -cmatch '[^a-zA-Z0-9:/_.-]' -or $link.Length -gt 1024 -or
            ([uri]$link).AbsoluteUri -cne $link) { throw 'Use a supported canonical HTTPS product page without query strings or fragments.' }
    }
    '  "' + $key + '": [' + (($values | ForEach-Object { '"' + $_ + '"' }) -join ', ') + ']'
}
$json = "{`n" + ($lines -join ",`n") + "`n}`n"
if ($json.Length -gt 4MB) { throw 'Directory exceeds the Toolbox download limit.' }
if ($original.Replace("`r`n","`n").TrimEnd() -ceq $json.TrimEnd()) { Write-Output 'No new product links.'; return }
if ($PSCmdlet.ShouldProcess($path, 'Update sorted package directory')) {
    $tmp = $path + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    [IO.File]::WriteAllText($tmp,$json)
    if ([IO.File]::ReadAllText($path) -cne $original) { throw 'Directory changed while hashing. Retry with the latest copy.' }
    [IO.File]::Replace($tmp,$path,[NullString]::Value)
    Write-Output "Saved $($keys.Count) hashes. Review git diff -- docs/package-links.json."
}
