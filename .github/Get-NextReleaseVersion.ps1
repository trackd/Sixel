<#
.SYNOPSIS
Select the next module release version.
.DESCRIPTION
Starts from the highest stable version in the manifest or published package list.
A build increment advances the third component for bugfixes. A minor increment
advances the second component and resets the build to zero.
.PARAMETER Version
Current manifest version.
.PARAMETER PublishedVersion
Published package versions. Prerelease versions are ignored.
.PARAMETER Increment
Version component to increment: Minor or Build.
.EXAMPLE
./.github/Get-NextReleaseVersion.ps1 -Version 0.4.7 -Increment Build
.EXAMPLE
./.github/Get-NextReleaseVersion.ps1 -Version 0.4.7 -Increment Minor
.OUTPUTS
System.Version. The next three-component release version.
.NOTES
Does not modify the manifest or publish a release.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [version]$Version,

    [AllowNull()]
    [AllowEmptyCollection()]
    [string[]]$PublishedVersion = @(),

    [ValidateSet('Minor', 'Build')]
    [string]$Increment = 'Minor'
)

$baseVersion = $Version
foreach ($published in $PublishedVersion) {
    if ($published -like '*-*') {
        continue
    }
    $stableVersion = [version](($published -split '\+', 2)[0])
    if ($stableVersion -gt $baseVersion) {
        $baseVersion = $stableVersion
    }
}

if ($Increment -eq 'Build') {
    [version]::new($baseVersion.Major, $baseVersion.Minor, [Math]::Max(0, $baseVersion.Build) + 1)
}
else {
    [version]::new($baseVersion.Major, $baseVersion.Minor + 1, 0)
}
