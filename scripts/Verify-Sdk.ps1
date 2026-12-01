[CmdletBinding()]
param(
    [string]$NavisworksInstallDir = "$env:ProgramW6432\Autodesk\Navisworks Manage 2027",
    [string]$ReportPath = ''
)
$ErrorActionPreference = 'Stop'
if (-not $ReportPath) { $ReportPath = Join-Path $PSScriptRoot '..\artifacts\sdk-compatibility.json' }
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Run this script with 64-bit Windows PowerShell (powershell.exe), not pwsh. It uses reflection-only metadata loading.' }
if (-not [Environment]::Is64BitProcess) { throw '64-bit Windows PowerShell is required.' }
$install = (Resolve-Path -LiteralPath $NavisworksInstallDir).Path
$resolver = [ResolveEventHandler]({
    param($sender, $eventArgs)
    $name = New-Object Reflection.AssemblyName($eventArgs.Name)
    $path = Join-Path $install ($name.Name + '.dll')
    if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::ReflectionOnlyLoadFrom($path) }
    return [Reflection.Assembly]::ReflectionOnlyLoad($eventArgs.Name)
}.GetNewClosure())
[AppDomain]::CurrentDomain.add_ReflectionOnlyAssemblyResolve($resolver)
try {
    $apiPath = Join-Path $install 'Autodesk.Navisworks.Api.dll'
    $clashPath = Join-Path $install 'Autodesk.Navisworks.Clash.dll'
    $api = [Reflection.Assembly]::ReflectionOnlyLoadFrom($apiPath)
    $clash = [Reflection.Assembly]::ReflectionOnlyLoadFrom($clashPath)
    foreach ($assembly in @($api, $clash)) {
        if ($assembly.GetName().Version.Major -ne 24) { throw "Expected API major 24 for Navisworks 2027: $($assembly.FullName)" }
    }
    $tests = $clash.GetType('Autodesk.Navisworks.Api.Clash.DocumentClashTests', $true)
    $signatures = @(
        'Void TestsInsertCopy(Autodesk.Navisworks.Api.GroupItem, Int32, Autodesk.Navisworks.Api.SavedItem)',
        'Void TestsMove(Autodesk.Navisworks.Api.GroupItem, Int32, Autodesk.Navisworks.Api.GroupItem, Int32)',
        'Void TestsReplaceWithCopy(Autodesk.Navisworks.Api.GroupItem, Int32, Autodesk.Navisworks.Api.SavedItem)'
    )
    $actual = @($tests.GetMethods() | ForEach-Object { $_.ToString() })
    foreach ($signature in $signatures) {
        if ($actual -notcontains $signature) { throw "SDK method mismatch: $signature" }
    }
    $result = $clash.GetType('Autodesk.Navisworks.Api.Clash.ClashResult', $true)
    foreach ($property in @('Center', 'Guid', 'Status', 'Comments', 'AssignedTo', 'HasSavedViewpoint', 'HasRedlines')) {
        if ($null -eq $result.GetProperty($property)) { throw "Missing ClashResult.$property" }
    }
    if ($api.GetType('Autodesk.Navisworks.Api.UnitConversion', $true).GetMethod('ScaleFactor').ReturnType.FullName -ne 'System.Double') {
        throw 'Missing UnitConversion.ScaleFactor API.'
    }
    [xml]$config = Get-Content -LiteralPath (Join-Path $install 'Roamer.exe.config')
    $framework = $config.configuration.startup.supportedRuntime.sku
    if ($framework -ne '.NETFramework,Version=v4.8') { throw "Unexpected Navisworks host framework: $framework" }
    $help = Join-Path $install 'api\NET\documentation\NET API.chm'
    $sample = Join-Path $install 'api\NET\examples\PlugIns\ClashDetective\ClashDetective.csproj'
    if (-not (Test-Path -LiteralPath $help) -or -not (Test-Path -LiteralPath $sample)) { throw 'The full 2027 .NET SDK help and Clash Detective samples are required.' }
    $report = [ordered]@{
        VerifiedUtc = [DateTime]::UtcNow.ToString('o')
        Installation = $install
        HostFramework = $framework
        ApiAssembly = $api.FullName
        ClashAssembly = $clash.FullName
        ApiFileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($apiPath).FileVersion
        ClashFileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($clashPath).FileVersion
        ApiSha256 = (Get-FileHash -LiteralPath $apiPath -Algorithm SHA256).Hash
        ClashSha256 = (Get-FileHash -LiteralPath $clashPath -Algorithm SHA256).Hash
        SdkHelp = $help
        SdkHelpSha256 = (Get-FileHash -LiteralPath $help -Algorithm SHA256).Hash
        VerifiedSignatures = $signatures
        CoordinateContract = 'Document.Units applies to document geometry; convert with UnitConversion.ScaleFactor(document.Units, Units.Meters). Known-distance in-host verification is still required.'
        TransactionContract = 'Commit is mandatory. Transactions batch edits for undo but do not support rollback. Recovery uses test copies.'
        RuntimeVerification = 'NOT RUN: native moves, complete saved-viewpoint/redline content, model-unit fixtures, Undo/Redo, recovery, and add-in loading require Navisworks.'
    }
    $parent = Split-Path -Parent ([IO.Path]::GetFullPath($ReportPath))
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $ReportPath -Encoding UTF8
    Write-Host "SDK metadata checks passed. Report: $ReportPath"
    $report | ConvertTo-Json -Depth 6
}
finally { [AppDomain]::CurrentDomain.remove_ReflectionOnlyAssemblyResolve($resolver) }
