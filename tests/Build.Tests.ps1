BeforeAll {
    $projectRoot = Split-Path -Parent $PSScriptRoot
    $powerShellPath = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
}

Describe 'Build launcher exit contract' -Tag Build {
    It 'Removes stale output and publishes the manifest version during a build' {
        $fixture = Join-Path $TestDrive 'rebuild'
        $project = Join-Path $fixture 'src/Sixel'
        $moduleSource = Join-Path $fixture 'module'
        $output = Join-Path $fixture 'output'
        $null = New-Item -ItemType Directory -Path $project, $moduleSource, $output, "$fixture/.github" -Force
        Copy-Item "$projectRoot/build.ps1", "$projectRoot/Sixel.build.ps1" -Destination $fixture
        Copy-Item "$projectRoot/.github/Restore-BuildDependency.ps1" -Destination "$fixture/.github"
        Copy-Item "$projectRoot/module/Sixel.psd1" -Destination $moduleSource
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>' |
            Set-Content -LiteralPath "$project/Sixel.csproj"
        Set-Content -LiteralPath "$output/obsolete.txt" -Value 'stale'

        & $powerShellPath -NoProfile -NonInteractive -File "$fixture/build.ps1" -SkipHelp -SkipTests

        $LASTEXITCODE | Should -Be 0
        Test-Path "$output/obsolete.txt" | Should -BeFalse
        $version = (Import-PowerShellDataFile "$moduleSource/Sixel.psd1").ModuleVersion
        (Import-PowerShellDataFile "$output/Sixel.psd1").ModuleVersion | Should -Be $version
        [Diagnostics.FileVersionInfo]::GetVersionInfo("$output/lib/net10.0/Sixel.dll").ProductVersion.Split('+')[0] |
            Should -Be $version
    }

    It 'Propagates task success and failure with CI=<CiValue>' -ForEach @(
        @{ CiValue = '' }
        @{ CiValue = 'true' }
    ) {
        $savedCi = $env:CI
        try {
            $env:CI = $CiValue
            & $powerShellPath -NoProfile -NonInteractive -File "$projectRoot/build.ps1" -Task Bootstrap *> $null
            $LASTEXITCODE | Should -Be 0
            & $powerShellPath -NoProfile -NonInteractive -File "$projectRoot/build.ps1" -Task MissingBuildTask *> $null
            $LASTEXITCODE | Should -Be 1
        }
        finally {
            $env:CI = $savedCi
        }
    }
}

Describe 'Built module contract' -Tag Build {
    It 'Ships the manifest version in the <Framework> assembly' -ForEach @(
        @{ Framework = 'net10.0' }
        @{ Framework = 'net472' }
    ) {
        $manifest = Import-PowerShellDataFile -LiteralPath "$projectRoot/output/Sixel.psd1"
        $assemblyPath = Join-Path $projectRoot "output/lib/$Framework/Sixel.dll"
        [Diagnostics.FileVersionInfo]::GetVersionInfo($assemblyPath).ProductVersion.Split('+')[0] |
            Should -Be $manifest.ModuleVersion
    }

    It 'Imports the built module and exports exactly the declared commands in a fresh process' {
        $probe = {
            param($path)
            $ErrorActionPreference = 'Stop'
            $null = Test-ModuleManifest -Path $path
            $manifest = Import-PowerShellDataFile -LiteralPath $path
            Import-Module $path -ErrorAction Stop
            $actual = @((Get-Module Sixel).ExportedCommands.Keys | Sort-Object)
            $expected = @($manifest.CmdletsToExport + $manifest.AliasesToExport | Sort-Object)
            if (Compare-Object $actual $expected) { throw 'Built module exports differ from its manifest.' }
        }
        & $powerShellPath -NoProfile -NonInteractive -Command $probe -args "$projectRoot/output/Sixel.psd1"
        $LASTEXITCODE | Should -Be 0
    }
}
