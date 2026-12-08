#Requires -Version 7.6
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [hashtable]$RequiredModule,
    [Parameter(Mandatory)]
    [string]$Path
)

$ErrorActionPreference = 'Stop'
$mirror = Get-PSResourceRepository -Name pwsh.gallery -ErrorAction SilentlyContinue
if (-not $mirror) {
    Register-PSResourceRepository -Name pwsh.gallery -Uri 'https://pwsh.gallery/index.json' -ApiVersion V3 -Priority 1 -Trusted
}
elseif ($mirror.Uri -ne [uri]'https://pwsh.gallery/index.json') {
    throw 'The pwsh.gallery repository must use https://pwsh.gallery/index.json.'
}
elseif ($mirror.Priority -ne 1 -or -not $mirror.Trusted) {
    Set-PSResourceRepository -Name pwsh.gallery -Priority 1 -Trusted
}
if (-not (Get-PSResourceRepository -Name PSGallery -ErrorAction SilentlyContinue)) {
    Register-PSResourceRepository -PSGallery -Priority 50
}

foreach ($module in $RequiredModule.GetEnumerator()) {
    $available = Get-Module -ListAvailable -FullyQualifiedName @{
        ModuleName = $module.Key
        ModuleVersion = $module.Value
    } | Where-Object { -not $_.PrivateData.PSData.Prerelease }
    if ($available) { continue }
    $null = New-Item -ItemType Directory -Path $Path -Force
    foreach ($repositoryName in 'pwsh.gallery', 'PSGallery') {
        try {
            Save-PSResource -Name $module.Key -Version "[$($module.Value),)" -Path $Path -Repository $repositoryName -TrustRepository -Quiet -ErrorAction Stop
            break
        }
        catch {
            if ($repositoryName -eq 'PSGallery') {
                throw "Could not restore $($module.Key) from pwsh.gallery or PSGallery: $($_.Exception.Message)"
            }
        }
    }
}
