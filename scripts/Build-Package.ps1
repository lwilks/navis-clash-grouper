[CmdletBinding()]
param([string]$NavisworksInstallDir = "$env:ProgramW6432\Autodesk\Navisworks Manage 2027")
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    & powershell.exe -NoProfile -File "$PSScriptRoot\Verify-Sdk.ps1" -NavisworksInstallDir $NavisworksInstallDir
    if ($LASTEXITCODE -ne 0) { throw 'SDK verification failed.' }
    & dotnet build SpatialClashGrouper.sln -c Release "-p:NavisworksInstallDir=$NavisworksInstallDir"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    & dotnet test tests/SpatialClashGrouper.Core.Tests/SpatialClashGrouper.Core.Tests.csproj -c Release --no-build --logger 'trx;LogFilePrefix=core-tests' --results-directory artifacts/test-results
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    $output = Join-Path $root 'src\SpatialClashGrouper.Navisworks2027\bin\Release\net48'
    $package = Join-Path $root 'artifacts\package'
    $plugin = Join-Path $package 'Plugins\SpatialClashGrouper.SCG'
    $dependencies = Join-Path $package 'Dependencies'
    New-Item -ItemType Directory -Path $plugin, $dependencies -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $output 'SpatialClashGrouper.SCG.dll') -Destination $plugin -Force
    Copy-Item -LiteralPath (Join-Path $output 'SpatialClashGrouper.Core.dll') -Destination $dependencies -Force
    Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $package -Force
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $package -Force
    Copy-Item -LiteralPath (Join-Path $root 'docs') -Destination $package -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $root 'artifacts\sdk-compatibility.json') -Destination $package -Force
    Get-ChildItem -LiteralPath $package -Recurse -File | ForEach-Object {
        [PSCustomObject]@{ Path = $_.FullName.Substring($package.Length + 1); SHA256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'artifacts\package-manifest.json') -Encoding UTF8
    Write-Host "Package staged at $package. Nothing was installed into Navisworks."
}
finally { Pop-Location }
