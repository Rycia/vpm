[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$UnityEditorPath,
    [string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$packageRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path
if (-not $OutputRoot) { $OutputRoot = Join-Path $projectRoot 'Logs\PackageExporterValidation' }
$runRoot = Join-Path $OutputRoot ('Run-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 6))
if ($runRoot -notlike '*PackageExporterValidation*') { throw 'OutputRoot must contain PackageExporterValidation so the fixture safety guard can identify disposable projects.' }
if (-not (Test-Path -LiteralPath $UnityEditorPath -PathType Leaf)) { throw 'Unity editor executable not found.' }
$sourceCode = Join-Path $packageRoot 'Editor\Rycia\PackageExporter'
$sourceProject = Join-Path $runRoot 'Source'
$cleanProject = Join-Path $runRoot 'CleanImport'
$editorVersion = (Get-Item -LiteralPath $UnityEditorPath).VersionInfo.ProductVersion
if ($editorVersion -notmatch '^\d+\.\d+\.\d+[a-z]\d+') { throw 'Could not read the Unity version from the editor executable.' }
$editorVersion = $Matches[0]

function New-ValidationProject([string]$destination) {
    New-Item -ItemType Directory -Force -Path "$destination\Assets\Exporter", "$destination\Packages", "$destination\ProjectSettings" | Out-Null
    Copy-Item -Path "$sourceCode\*.cs", "$sourceCode\*.asmdef", "$sourceCode\*.meta" -Destination "$destination\Assets\Exporter"
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PackageExporterValidation.cs') -Destination "$destination\Assets\Exporter"
    Set-Content -LiteralPath "$destination\Packages\manifest.json" -Value '{"dependencies":{"com.unity.nuget.newtonsoft-json":"3.2.1","com.unity.modules.physics":"1.0.0","com.unity.modules.animation":"1.0.0","com.unity.modules.imgui":"1.0.0","com.unity.modules.jsonserialize":"1.0.0","com.unity.modules.imageconversion":"1.0.0"}}'
    Set-Content -LiteralPath "$destination\ProjectSettings\ProjectVersion.txt" -Value ("m_EditorVersion: " + $editorVersion)
}
function Invoke-Unity([string]$destination, [string]$method, [string]$logName, [bool]$quit = $true) {
    $arguments = @('-batchmode', '-nographics', '-projectPath', ('"' + $destination + '"'), '-executeMethod', ('Rycia.PackageExporter.PackageExporterValidation.' + $method), '-logFile', ('"' + (Join-Path $runRoot $logName) + '"'))
    if ($quit) { $arguments += '-quit' }
    $job = Start-Process -FilePath $UnityEditorPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $job.WaitForExit(900000)) { $job.Kill(); throw "Unity timed out. See $logName" }
    if ($job.ExitCode -ne 0) { throw "Unity failed ($($job.ExitCode)). See $(Join-Path $runRoot $logName)" }
}

New-ValidationProject $sourceProject
New-Item -ItemType Directory -Force -Path "$sourceProject\Assets\FixtureSupport", "$sourceProject\Packages\com.rycia.exporter-test", "$sourceProject\Packages\com.rycia.exporter-transitive" | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ExporterFixture.cs') -Destination "$sourceProject\Assets\FixtureSupport"
Set-Content -LiteralPath "$sourceProject\Assets\FixtureSupport\Rycia.ExporterFixture.asmdef" -Value '{"name":"Rycia.ExporterFixture"}'
Set-Content -LiteralPath "$sourceProject\Assets\FixtureSupport\UnrelatedScript.cs" -Value 'public sealed class UnrelatedScript : UnityEngine.MonoBehaviour {}'
Set-Content -LiteralPath "$sourceProject\Packages\com.rycia.exporter-test\package.json" -Value '{"name":"com.rycia.exporter-test","displayName":"Exporter External Fixture","version":"1.2.3","vpmDependencies":{"com.rycia.exporter-transitive":"1.0.0"}}'
Set-Content -LiteralPath "$sourceProject\Packages\com.rycia.exporter-test\ExporterExternalMarker.cs" -Value 'public sealed class ExporterExternalMarker : UnityEngine.MonoBehaviour {}'
Set-Content -LiteralPath "$sourceProject\Packages\com.rycia.exporter-test\Rycia.ExportExternal.asmdef" -Value '{"name":"Rycia.ExportExternal"}'
Set-Content -LiteralPath "$sourceProject\Packages\com.rycia.exporter-transitive\package.json" -Value '{"name":"com.rycia.exporter-transitive","version":"1.0.0"}'
Invoke-Unity $sourceProject 'Run' 'acceptance.log'
& py -3 (Join-Path $PSScriptRoot 'inspect_archive.py') $sourceProject
if ($LASTEXITCODE -ne 0) { throw 'Archive validation failed.' }
Add-Content -LiteralPath "$sourceProject\Assets\Exporter\PackageExporterValidation.cs" -Value '// Force recompilation for persistence verification.'
Invoke-Unity $sourceProject 'VerifyPersistence' 'persistence.log'
Invoke-Unity $sourceProject 'RunRepack' 'repack.log'
Invoke-Unity $sourceProject 'RunEstimates' 'estimates.log'

New-ValidationProject $cleanProject
Copy-Item -LiteralPath "$sourceProject\Packages\com.rycia.exporter-test", "$sourceProject\Packages\com.rycia.exporter-transitive" -Destination "$cleanProject\Packages" -Recurse
Copy-Item -LiteralPath "$sourceProject\ValidationOutput\export-path.txt" -Destination "$cleanProject\import-path.txt"
Invoke-Unity $cleanProject 'Import' 'import.log' $false
Write-Output "Validation passed. Reports and disposable projects: $runRoot"
