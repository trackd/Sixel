Describe 'Release artifact selection' -Tag 'Build' {
    BeforeAll {
        $assetScript = Join-Path $PSScriptRoot '../.github/Get-ReleaseAsset.ps1'
    }

    It 'Returns the exact module package without changing its contents' {
        $directory = Join-Path $TestDrive 'valid'
        New-Item -Path $directory -ItemType Directory | Out-Null
        $package = Join-Path $directory 'Sixel.2.3.0.nupkg'
        Set-Content -LiteralPath $package -Value 'package fixture'
        $hash = (Get-FileHash -LiteralPath $package).Hash

        $asset = & $assetScript -Version '2.3.0' -Path $directory

        $asset | Should-HaveType ([IO.FileInfo])
        $asset.FullName | Should-BeString -CaseSensitive $package
        (Get-FileHash -LiteralPath $package).Hash | Should-BeString -CaseSensitive $hash
    }

    It 'Rejects missing, mismatched and incorrectly cased packages (<Name>)' -ForEach @(
        @{ Name = 'missing'; FileName = $null }
        @{ Name = 'wrong version'; FileName = 'Sixel.2.2.0.nupkg' }
        @{ Name = 'wrong case'; FileName = 'sixel.2.3.0.nupkg' }
    ) {
        $directory = Join-Path $TestDrive $Name
        New-Item -Path $directory -ItemType Directory | Out-Null
        if ($FileName) {
            Set-Content -LiteralPath (Join-Path $directory $FileName) -Value 'fixture'
        }
        { & $assetScript -Version '2.3.0' -Path $directory } | Should-Throw -ExceptionMessage '*Expected exactly one release asset*'
    }

    It 'Rejects duplicate packages from separate downloaded artifact folders' {
        $directory = Join-Path $TestDrive 'duplicates'
        foreach ($folder in @('first', 'second')) {
            $child = Join-Path $directory $folder
            New-Item -Path $child -ItemType Directory -Force | Out-Null
            Set-Content -LiteralPath (Join-Path $child 'Sixel.2.3.0.nupkg') -Value 'fixture'
        }
        { & $assetScript -Version '2.3.0' -Path $directory } | Should-Throw -ExceptionMessage '*found 2*'
    }

    It 'Rejects unexpected files alongside the expected module package' {
        $directory = Join-Path $TestDrive 'unexpected'
        New-Item -Path $directory -ItemType Directory | Out-Null
        Set-Content -LiteralPath (Join-Path $directory 'Sixel.2.3.0.nupkg') -Value 'fixture'
        Set-Content -LiteralPath (Join-Path $directory 'extra.txt') -Value 'fixture'
        { & $assetScript -Version '2.3.0' -Path $directory } | Should-Throw -ExceptionMessage '*unexpected files*'
    }
}

Describe 'Release version' -Tag 'Build' {
    BeforeAll {
        $projectRoot = Split-Path -Parent $PSScriptRoot
    }

    It 'Selects <Expected> for a <Increment> release above stable published versions' -ForEach @(
        @{ Increment = 'Minor'; Version = '0.7.2'; Published = @('0.7.1'); Expected = '0.8.0' }
        @{ Increment = 'Build'; Version = '0.7.2'; Published = @('0.7.1'); Expected = '0.7.3' }
        @{ Increment = 'Build'; Version = '0.7.2'; Published = @('0.8.4', '0.9.0-preview1'); Expected = '0.8.5' }
        @{ Increment = 'Minor'; Version = '0.7.2'; Published = @('0.8.4', '0.9.0-preview1'); Expected = '0.9.0' }
    ) {
        $version = & (Join-Path $projectRoot '.github/Get-NextReleaseVersion.ps1') -Version $Version -PublishedVersion $Published -Increment $Increment
        $version | Should-HaveType ([version])
        $version.ToString() | Should-BeString -CaseSensitive $Expected
    }

    It 'Updates only the manifest version' {
        $path = Join-Path $TestDrive 'Sixel.psd1'
        $source = Get-Content -LiteralPath (Join-Path $projectRoot 'module/Sixel.psd1') -Raw
        Set-Content -LiteralPath $path -Value $source -NoNewline

        & (Join-Path $projectRoot '.github/Set-ModuleVersion.ps1') -Version '2.3.0' -Path $path

        (Import-PowerShellDataFile -LiteralPath $path).ModuleVersion | Should-Be '2.3.0'
        $expected = [regex]::Replace($source, "(?m)^(\s*ModuleVersion\s*=\s*')[^']+(')", '${1}2.3.0${2}')
        (Get-Content -LiteralPath $path -Raw) | Should-BeString -CaseSensitive $expected
    }

    It 'Rejects ambiguous manifest versions without changing the file' {
        $path = Join-Path $TestDrive 'ambiguous.psd1'
        $source = "ModuleVersion = '1.0.0'`nModuleVersion = '1.1.0'"
        Set-Content -LiteralPath $path -Value $source -NoNewline

        { & (Join-Path $projectRoot '.github/Set-ModuleVersion.ps1') -Version '2.3.0' -Path $path } | Should-Throw -ExceptionMessage '*Expected one ModuleVersion*'
        (Get-Content -LiteralPath $path -Raw) | Should-BeString -CaseSensitive $source
    }

}

