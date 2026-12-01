[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
param(
    [string]$NavisworksInstallDir = "$env:ProgramW6432\Autodesk\Navisworks Manage 2027",
    [string]$PackageDir = ''
)
$ErrorActionPreference = 'Stop'
if (-not $PackageDir) { $PackageDir = Join-Path $PSScriptRoot '..\artifacts\package' }
if (-not $WhatIfPreference -and (Get-Process -Name Roamer -ErrorAction SilentlyContinue)) { throw 'Close Navisworks before installing or updating the add-in.' }
$sourcePlugin = Join-Path $PackageDir 'Plugins\SpatialClashGrouper.SCG\SpatialClashGrouper.SCG.dll'
$sourceCore = Join-Path $PackageDir 'Dependencies\SpatialClashGrouper.Core.dll'
foreach ($file in @($sourcePlugin, $sourceCore)) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Package missing: $file. Run Build-Package.ps1 first." }
}
$apiPath = Join-Path $NavisworksInstallDir 'Autodesk.Navisworks.Api.dll'
if ([Reflection.AssemblyName]::GetAssemblyName($apiPath).Version.Major -ne 24) { throw 'The installation is not Navisworks 2027.' }
$pluginDir = Join-Path $NavisworksInstallDir 'Plugins\SpatialClashGrouper.SCG'
$dependencyDir = Join-Path $NavisworksInstallDir 'Dependencies'
if ($PSCmdlet.ShouldProcess($NavisworksInstallDir, 'Install/update Spatial Clash Grouper DLLs (requires write permission, normally an elevated PowerShell)')) {
    New-Item -ItemType Directory -Path $pluginDir, $dependencyDir -Force | Out-Null
    Copy-Item -LiteralPath $sourceCore -Destination $dependencyDir -Force
    Copy-Item -LiteralPath $sourcePlugin -Destination $pluginDir -Force
    Write-Host 'Installed. Start Navisworks Manage 2027 and use Add-Ins > Spatial Clash Grouper. Test on a disposable model copy first.'
}
