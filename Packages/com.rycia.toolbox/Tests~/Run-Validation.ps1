[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$UnityEditorPath,
    [string]$ProjectPath = (Join-Path $PSScriptRoot '..\..\..'),
    [switch]$LiveGallery,
    [string]$SamplePackage,
    [string]$SampleIcon,
    [string[]]$VariantPaths
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath $ProjectPath).Path
$src = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\Editor')).Path
$data = Join-Path (Split-Path -Parent $UnityEditorPath) 'Data'
$check = Join-Path ([IO.Path]::GetTempPath()) ('Rycia-Toolbox-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($check)
$library = Get-ChildItem -LiteralPath "$project\Library\PackageCache" -Directory -Filter 'com.unity.nuget.newtonsoft-json@*' | Select-Object -First 1
if (!$library) { throw "Open this project in Unity first so Package Manager can resolve Newtonsoft JSON." }
Copy-Item -LiteralPath "$($library.FullName)\Runtime\Newtonsoft.Json.dll" -Destination $check
$api = Join-Path $data 'UnityReferenceAssemblies\unity-4.8-api'
$references = @("$check\Newtonsoft.Json.dll","$api\mscorlib.dll","$api\System.dll","$api\System.Net.Http.dll","$api\System.Core.dll","$api\System.IO.Compression.dll","$api\System.Runtime.Serialization.dll","$api\System.Xml.dll")
$references += (Get-ChildItem -LiteralPath "$api\Facades" -Filter '*.dll').FullName
$references += (Get-ChildItem -LiteralPath "$data\Managed\UnityEngine" -Filter '*.dll').FullName
$references | ForEach-Object { '-r:"' + $_ + '"' } | Set-Content -LiteralPath "$check\references.rsp" -Encoding UTF8
$compiler = "$data\DotNetSdkRoslyn\csc.dll"
$dotnet = "$data\NetCoreRuntime\dotnet.exe"
$common = @($compiler,'/nologo','/nostdlib','/langversion:9.0',"@$check\references.rsp")
& $dotnet @common /target:library "/out:$check\Toolbox.dll" "$src\*.cs"
if ($LASTEXITCODE) { throw 'Editor assembly compilation failed.' }
$logic = 'ryToolboxItch','ryToolboxPatreon','ryToolboxRedSim','ryToolboxZip','ryLibraryScanner','ryPackageInspection','ryToolboxData','ryToolboxCatalog','ryToolboxImages','ryModelReader','ryToolboxMotion','ryToolboxMedia','ryInstallationEvidence','ryYouTubeSession','ryStoreClient','ryStoreMetadata','ryStoreMarkdown','ryProductLayout','ryPackageLinks','ryListingTools','ryFolderIcon','ryTitles','ryStoreCredentials','ryStoreHttps','ryToolboxShop' | ForEach-Object { Join-Path $src "$_.cs" }
$logic += @("$src\ryExportGuide.cs","$src\ryGalleryDownload.cs","$src\ryKnownAssets.cs","$src\ryArchiveDependencies.cs")
& $dotnet @common /target:exe /nowarn:0649 "/out:$check\Checks.exe" @logic "$PSScriptRoot\ToolboxChecks.cs"
if ($LASTEXITCODE) { throw 'Fixture compilation failed.' }
$directoryFile = Join-Path $PSScriptRoot '..\..\..\database'
if (Test-Path -LiteralPath $directoryFile) {
    $site = Join-Path $check 'site'
    & python -B (Join-Path $PSScriptRoot '../../../scripts/Build-Site.py') $site
    if ($LASTEXITCODE) { throw 'Site or database validation failed.' }
    Copy-Item -LiteralPath "$site/package-links" -Destination $check -Recurse
}
$arguments = @("$check\Checks.exe")
$examples=Join-Path $PSScriptRoot '..\..\com.rycia.packageexporter\Documentation~\Examples'
if (Test-Path -LiteralPath $examples) { Copy-Item -LiteralPath $examples -Destination "$check\Examples" -Recurse }
if ($LiveGallery) { $arguments += "--live-gallery" }
if ($SamplePackage) { $arguments += (Resolve-Path -LiteralPath $SamplePackage).Path }
if ($SamplePackage -and $SampleIcon) { $arguments += (Resolve-Path -LiteralPath $SampleIcon).Path }
if ($SamplePackage -and $SampleIcon -and $VariantPaths) { $arguments += $VariantPaths }
& "$data\MonoBleedingEdge\bin\mono.exe" @arguments
if ($LASTEXITCODE) { throw 'One or more checks failed.' }
