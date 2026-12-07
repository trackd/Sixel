# Runs only in the isolated ConPTY diagnostic, never in the user's terminal.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ResultPath)
$ErrorActionPreference = 'Stop'
try {
    $projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
    Import-Module (Join-Path $projectRoot 'output/Sixel.psd1') -ErrorAction Stop
    $results = @(
        foreach ($protocol in 'Sixel', 'KittyGraphicsProtocol', 'InlineImageProtocol', 'GoodImageProtocol') {
            $image = ConvertTo-Sixel -Path (Join-Path $projectRoot 'assets/cog.png') -Width 2 -Protocol $protocol -Force -ErrorAction Stop
            $formatted = $image | Out-String -Width 80
            [pscustomobject]@{
                Protocol = $protocol
                PayloadIntact = $formatted.Contains([string]$image)
                Reserved = $formatted.StartsWith("$([char]27)D")
                Restored = $formatted.Contains("$([char]27)8")
                ModesUntouched = $formatted -notmatch '\x1b\[\?'
                Height = $image.Height
            }
            $image | Out-Default
        }
    )
    $probeBeforeResize = [Sixel.Terminal.Compatibility]::RuntimeProbeAttempted
    $flags = [Reflection.BindingFlags]'Static,NonPublic'
    $requiresProbe = [Sixel.Terminal.Compatibility].GetProperty('RequiresRuntimeProbe', $flags)
    # Seed a prior completed probe without leaving a first batch of ConPTY
    # replies in flight, then invalidate its window snapshot. Exercise the same
    # lazy probe helper as eligible interactive conversions (this fixture is a
    # noninteractive -File host, so the cmdlet itself must not take input ownership).
    [Sixel.Terminal.Compatibility]::SetCellSize(7, 15)
    [Sixel.Terminal.Compatibility].GetField('_runtimeProbeAttempted', $flags).SetValue($null, $true)
    [Sixel.Terminal.Compatibility].GetField('_runtimeProbeCompleted', $flags).SetValue($null, $true)
    [Sixel.Terminal.Compatibility].GetField('_lastWindowWidth', $flags).SetValue($null, -1)
    $requiredAfterResize = $requiresProbe.GetValue($null)
    [Sixel.Terminal.Compatibility].GetMethod('EnsureRuntimeProbe', $flags).Invoke($null, @())
    $completedAfterResize = -not $requiresProbe.GetValue($null)
    [IO.File]::WriteAllText($ResultPath, (@{
        Results = $results
        ProbeAttempted = $probeBeforeResize
        RequiredAfterResize = $requiredAfterResize
        CompletedAfterResize = $completedAfterResize
        CellWidthAfterResize = [Sixel.Terminal.Compatibility]::GetCellSize().PixelWidth
        CellHeightAfterResize = [Sixel.Terminal.Compatibility]::GetCellSize().PixelHeight
        Viewport = [Console]::WindowHeight
    } | ConvertTo-Json -Depth 4 -Compress))
}
catch {
    [IO.File]::WriteAllText($ResultPath, (@{ Error = $_.Exception.ToString() } | ConvertTo-Json -Compress))
    exit 1
}
