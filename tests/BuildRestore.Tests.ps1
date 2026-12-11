Describe 'Build dependency restore' -Tag Build {
    BeforeAll {
        # The build worker may already hold a different copy; a second copy of the
        # same assembly identity cannot load into the process.
        if (-not (Get-Module Microsoft.PowerShell.PSResourceGet)) {
            Import-Module Microsoft.PowerShell.PSResourceGet -ErrorAction Stop
        }
        $restoreScript = Join-Path $PSScriptRoot '../.github/Restore-BuildDependency.ps1'
    }

    BeforeEach {
        $destination = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        Mock Get-PSResourceRepository {
            [pscustomobject]@{ Uri = [uri]'https://pwsh.gallery/index.json'; Priority = 1; Trusted = $true }
        }
        Mock Get-Module { $null } -ParameterFilter { $null -ne $FullyQualifiedName }
        Mock Register-PSResourceRepository {}
        Mock Set-PSResourceRepository {}
    }

    It 'Registers the V3 mirror and restores a missing dependency locally' {
        Mock Get-PSResourceRepository { $null }
        Mock Save-PSResource {
            Set-Content -LiteralPath (Join-Path $Path 'restored.txt') -Value "$Name $Version $Repository"
        }

        & $restoreScript -RequiredModule @{ BuildProbe = '1.2.3' } -Path $destination

        Get-Content (Join-Path $destination 'restored.txt') | Should-Be 'BuildProbe [1.2.3,) pwsh.gallery'
        Should-Invoke Register-PSResourceRepository -Times 1 -Exactly -ParameterFilter {
            $Name -eq 'pwsh.gallery' -and $Uri -eq 'https://pwsh.gallery/index.json' -and
            $ApiVersion -eq 'V3' -and $Priority -eq 1 -and $Trusted
        }
    }

    It 'Falls back to PSGallery when the mirror fails' {
        Mock Save-PSResource {
            if ($Repository[0] -eq 'pwsh.gallery') { throw 'Mirror unavailable' }
            Set-Content -LiteralPath (Join-Path $Path 'restored.txt') -Value "$Name $Version $Repository"
        }

        & $restoreScript -RequiredModule @{ BuildProbe = '1.2.3' } -Path $destination

        Get-Content (Join-Path $destination 'restored.txt') | Should-Be 'BuildProbe [1.2.3,) PSGallery'
    }

    It 'Fails when both repositories fail' {
        Mock Save-PSResource { throw 'Repository unavailable' }
        { & $restoreScript -RequiredModule @{ BuildProbe = '1.2.3' } -Path $destination } |
            Should-Throw -ExceptionMessage '*Could not restore BuildProbe from pwsh.gallery or PSGallery*'
    }

    It 'Reuses an available stable dependency without network restore' {
        Mock Get-Module { [pscustomobject]@{ Version = [version]'1.2.4'; PrivateData = @{} } } -ParameterFilter { $null -ne $FullyQualifiedName }
        Mock Save-PSResource { throw 'Network restore attempted while offline' }

        & $restoreScript -RequiredModule @{ BuildProbe = '1.2.3' } -Path $destination

        Should-Invoke Save-PSResource -Times 0 -Exactly
        Test-Path $destination | Should-BeFalse
    }

    It 'Does not accept a prerelease as the stable build dependency' {
        Mock Get-Module {
            [pscustomobject]@{ PrivateData = @{ PSData = @{ Prerelease = 'preview1' } } }
        } -ParameterFilter { $null -ne $FullyQualifiedName }
        Mock Save-PSResource { Set-Content (Join-Path $Path 'restored.txt') 'stable' }

        & $restoreScript -RequiredModule @{ BuildProbe = '1.2.3' } -Path $destination

        Get-Content (Join-Path $destination 'restored.txt') | Should-Be 'stable'
    }

    It 'Rejects an existing mirror with an unexpected endpoint before restoring' {
        Mock Get-PSResourceRepository { [pscustomobject]@{ Uri = [uri]'https://example.invalid' } }
        Mock Save-PSResource {}
        { & $restoreScript -RequiredModule @{ BuildProbe = '1.2.3' } -Path $destination } |
            Should-Throw -ExceptionMessage '*must use https://pwsh.gallery/index.json*'
        Should-Invoke Save-PSResource -Times 0 -Exactly
    }
}
