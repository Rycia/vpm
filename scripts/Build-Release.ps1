#Requires -Version 7.2
[CmdletBinding()]
param([ValidatePattern('^com\.rycia\.[a-z0-9-]+$')][string]$Id='com.rycia.toolbox')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$source=Join-Path $root "Packages/$Id"
# Define the files that can ship for each public package. Never enumerate sibling packages.
$allowed=@{
    'com.rycia.avatardependencies'='^(package\.json(\.meta)?|Documentation~/Setup\.md)$'
    'com.rycia.worlddependencies'='^(package\.json(\.meta)?|Documentation~/Setup\.md)$'
    'com.rycia.minitools'='^(package\.json(\.meta)?|Editor\.meta|Editor/((MinitoolsMenu|ryCopyArmatureTransforms|ryCopyBlendshapeValues|ryHierarchyMenu|ryObjectShortcuts|rySelectionMaterials|ryShaderCommands|ryTexturesBulkOptimize)\.cs|Rycia\.Minitools\.Editor\.asmdef)(\.meta)?|Documentation~/Minitools\.md)$'
    'com.rycia.toolbox'='^(package\.json(\.meta)?|Editor\.meta|Editor/[\w.]+\.(cs|asmdef)(\.meta)?|Documentation~/Toolbox\.md)$'
    'com.rycia.packageexporter'='^(package\.json(\.meta)?|Editor(\/Rycia(\/PackageExporter)?)?\.meta|Editor/Rycia/PackageExporter/(ryPackage[A-Za-z]+\.cs|Rycia\.PackageExporter\.Editor\.asmdef)(\.meta)?|Documentation~/(Package Exporter\.md|Examples/ExampleAvatar v1( Dependencies\.txt|\.alcomrepositories)))$'
}
if (!$allowed.ContainsKey($Id)) {throw "No release rules defined for $Id"}
$manifest=Get-Content -Raw -LiteralPath "$source/package.json" | ConvertFrom-Json -AsHashtable
if ($manifest.name -cne $Id -or $manifest.version -notmatch '^\d+\.\d+\.\d+$') {throw 'Check the package name and version'}
$version=$manifest.version
if ($manifest.ryciaBuild -cnotmatch '^([0-9]{4})\.([1-9][0-9]?)\.([1-9][0-9]?)\.([1-9][0-9]*)$') {
    throw 'Set ryciaBuild to year.month.day.build, starting at build 1.'
}
$day=[datetime]::new([int]$Matches[1],[int]$Matches[2],[int]$Matches[3])
$expectedVersion="{0}.{1}.{2}" -f $day.Year,($day.Month*100+$day.Day),$Matches[4]
if ($version -cne $expectedVersion) {throw "Set version to $expectedVersion for build $($manifest.ryciaBuild)"}
$tag="$Id-$version"
$index=Join-Path $root 'site/index.json'
$listing=if (Test-Path -LiteralPath $index) {Get-Content -Raw -LiteralPath $index | ConvertFrom-Json -AsHashtable} else {
    [ordered]@{name='Rycia';id='com.rycia.vpm';url='https://vpm.rycia-soulblight.net/index.json';author='Rycia';packages=@{}}
}
if ($listing.id -ne 'com.rycia.vpm' -or $listing.packages.Contains('com.rycia.avatarkit')) {throw 'Unexpected listing'}
[void][IO.Directory]::CreateDirectory("$root/dist")
$zip=Join-Path $root "dist/$tag.zip"
$temp="$zip.$([Guid]::NewGuid().ToString('N')).new"
$stream=[IO.Compression.ZipFile]::Open($temp,'Create')
try {
    foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File -Force | Sort-Object FullName -CaseSensitive -Culture en-US) {
        $path=[IO.Path]::GetRelativePath($source,$file.FullName).Replace('\','/')
        if ($path.StartsWith('Tests~/')) {continue}
        if ($path -cnotmatch $allowed[$Id] -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Unexpected package file $path"}
        if ($path.StartsWith('Editor/') -and !$path.EndsWith('.meta') -and !(Test-Path -LiteralPath "$file.meta")) {throw "Missing Unity metadata for $path"}
        $entry=$stream.CreateEntry($path)
        $entry.LastWriteTime=[DateTimeOffset]'2000-01-01T00:00:00Z'
        $output=$entry.Open()
        try {
            $inputFile=$file.OpenRead()
            try { $inputFile.CopyTo($output) } finally { $inputFile.Dispose() }
        } finally { $output.Dispose() }
    }
} finally {$stream.Dispose()}
$manifest.url = "https://vpm.rycia-soulblight.net/downloads/$tag.zip"
$manifest.zipSHA256=(Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash.ToLowerInvariant()
if (!$listing.packages.Contains($Id)) {$listing.packages[$Id]=@{versions=@{}}}
$versions=$listing.packages[$Id].versions
if ($versions.Contains($version) -and $versions[$version].zipSHA256 -ne $manifest.zipSHA256) {
    throw "Release $tag has changed. Inspect $temp and bump the version before rebuilding."
}
[IO.File]::Move($temp,$zip,$true)
[void][IO.Directory]::CreateDirectory("$root/site/downloads")
$download = "$root/site/downloads/$tag.zip"
if (Test-Path -LiteralPath $download) {
    if ((Get-FileHash -LiteralPath $download).Hash -ne $manifest.zipSHA256) { throw "Published archive already exists with different bytes: $tag" }
} else { [IO.File]::Copy($zip, $download) }
$versions[$version]=$manifest
[IO.File]::WriteAllText($index,($listing | ConvertTo-Json -Depth 50).Replace([string][char]13,'')+[char]10)
Write-Output "$zip  $($manifest.zipSHA256)"
