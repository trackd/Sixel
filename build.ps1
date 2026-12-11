#! /usr/bin/pwsh
#Requires -Version 7.6
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',
    [switch] $SkipHelp,
    [switch] $SkipTests,
    [string] $Task
)

$ErrorActionPreference = 'Stop'

# Minimum stable build dependencies, restored locally through PSResourceGet.
$requiredModules = @{
    InvokeBuild = '5.14.23'
    'Microsoft.PowerShell.PlatyPS' = '1.0.4'
    Pester = '6.3.0'
    'Microsoft.PowerShell.PSResourceGet' = '1.3.1'
}
$modulePath = Join-Path $PSScriptRoot '.tools' 'Modules'
$env:PSModulePath = $modulePath + [IO.Path]::PathSeparator + $env:PSModulePath
Import-Module Microsoft.PowerShell.PSResourceGet -ErrorAction Stop
& (Join-Path $PSScriptRoot '.github/Restore-BuildDependency.ps1') -RequiredModule $requiredModules -Path $modulePath
$moduleImports = @(
    foreach ($module in $requiredModules.GetEnumerator()) {
        $installed = Get-Module -ListAvailable -FullyQualifiedName @{
            ModuleName = $module.Key
            ModuleVersion = $module.Value
        } | Where-Object { -not $_.PrivateData.PSData.Prerelease } |
            Sort-Object Version -Descending | Select-Object -First 1
        if (-not $installed) {
            throw "Build dependency $($module.Key) $($module.Value) is not available after bootstrap."
        }
        $installed.Path
    }
)

$buildParameters = @{
    Configuration = $Configuration
    SkipHelp      = $SkipHelp.IsPresent
    SkipTests     = $SkipTests.IsPresent
    File          = Join-Path $PSScriptRoot 'Sixel.build.ps1'
    Task          = 'All'
    Result        = 'buildResult'
    Safe          = $true
}
if ($Task) {
    $buildParameters.Task = $Task
}

# Keep binary module imports in a short-lived build process and propagate failures to CI.
$worker = {
    param($parameters, $moduleImports)
    $ErrorActionPreference = 'Stop'
    foreach ($module in $moduleImports) {
        Import-Module -Name $module -ErrorAction Stop
    }
    Invoke-Build @parameters
    if ($buildResult.Error) { exit 1 }
}
$executable = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
& $executable -NoProfile -NonInteractive -Command $worker -args $buildParameters, $moduleImports
exit $LASTEXITCODE
