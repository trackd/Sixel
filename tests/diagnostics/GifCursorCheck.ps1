<#
.SYNOPSIS
Measures GIF playback cursor drift in a dedicated terminal.
.DESCRIPTION
Compares finite Sixel playback with different loop counts, consecutive formatted GIFs,
and native Kitty animation. Writes measured and expected positions to JSON.
.PARAMETER Name
Unique report name.
.PARAMETER Path
GIF to display. A small two-frame GIF makes frame changes easy to inspect.
.PARAMETER CellWidth
Previously measured cell width in pixels.
.PARAMETER CellHeight
Previously measured cell height in pixels.
.EXAMPLE
pwsh.exe -NoProfile -File ./tests/diagnostics/GifCursorCheck.ps1 -Name Rio -Path ./assets/excited.gif -CellWidth 8 -CellHeight 17
.EXAMPLE
pwsh.exe -NoProfile -File ./tests/diagnostics/GifCursorCheck.ps1 -Name Zellij -Path ./artifacts/compat-colour.gif -CellWidth 8 -CellHeight 20
.OUTPUTS
Interactive output and artifacts/gif-<Name>-report.json.
.NOTES
Use a dedicated terminal. Queries run between complete uploads, never inside a frame upload.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][ValidateRange(1,1000)][int]$CellWidth,
    [Parameter(Mandatory)][ValidateRange(1,1000)][int]$CellHeight
)
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Import-Module (Join-Path $projectRoot 'output/Sixel.psd1')
[Sixel.Terminal.Compatibility]::SetCellSize($CellWidth, $CellHeight)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$PSStyle.OutputRendering = 'Ansi'
$reportPath = Join-Path $projectRoot "artifacts/gif-$Name-report.json"
$report = [ordered]@{ Name = $Name; CellWidth = $CellWidth; CellHeight = $CellHeight; Sixel = @(); Bottom = @(); Native = @(); Consecutive = @() }

function Get-CursorReport {
    [Sixel.Terminal.Compatibility]::GetControlSequenceResponse('[6n')
}

function Save-Report {
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $reportPath
}

function Send-NativeAnimation {
    param([string]$Packet)
    $modeType = [Sixel.Terminal.Compatibility].Assembly.GetType('Sixel.Terminal.QueryInputMode')
    $mode = [Activator]::CreateInstance($modeType, $true)
    $reply = [Text.StringBuilder]::new()
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try {
        [Console]::Write($Packet + "`e[c")
        [Console]::Out.Flush()
        do {
            if ([Console]::KeyAvailable) { [void]$reply.Append([Console]::ReadKey($true).KeyChar) }
            else { Start-Sleep -Milliseconds 1 }
            if ($reply.ToString() -match '\x1b\[\?[0-9;]*c$') { break }
        } while ($clock.ElapsedMilliseconds -lt 2000)
    }
    finally { $mode.Dispose() }
    return $reply.ToString()
}

try {
    $gif = ConvertTo-SixelGif -Path $Path -Width 12 -LoopCount 1 -Force -ErrorAction Stop
    $report.FrameCount = $gif.FrameCount
    $report.Width = $gif.Width
    $report.Height = $gif.Height
    foreach ($loops in 1,3,7) {
        [Console]::Write("`e[2J`e[H$Name Sixel GIF | loops=$loops | frames=$($gif.FrameCount)`r`nANCHOR must stay on this row`e[5;1H")
        $gif.LoopCount = $loops
        $before = Get-CursorReport
        $report.PlayingLoops = $loops
        Save-Report
        [Sixel.Protocols.GifToSixel]::PlaySixelGif($gif, [Threading.CancellationToken]::None)
        $after = Get-CursorReport
        $expected = "`e[$(6 + $gif.Height);1R"
        $report.Sixel += @{ Loops = $loops; Before = $before; After = $after; Expected = $expected; Pass = $after -ceq $expected }
        [Console]::WriteLine("AFTER GIF loops=$loops")
        Save-Report
    }

    foreach ($loops in 1,3,7) {
        $rows = [Console]::WindowHeight
        $origin = $rows - $gif.Height
        [Console]::Write("`e[2J`e[H$Name bottom GIF | loops=$loops`r`nANCHOR: one initial scroll only`e[$origin;1H")
        $gif.LoopCount = $loops
        $before = Get-CursorReport
        $report.PlayingBottomLoops = $loops
        Save-Report
        [Sixel.Protocols.GifToSixel]::PlaySixelGif($gif, [Threading.CancellationToken]::None)
        $after = Get-CursorReport
        $expected = "`e[$rows;1R"
        $report.Bottom += @{ Loops = $loops; Before = $before; After = $after; Expected = $expected; Pass = $after -ceq $expected }
        Save-Report
    }

    [Console]::Write("`e[2J`e[H$Name consecutive formatted Sixel GIFs`r`n")
    $gif.LoopCount = 2
    foreach ($index in 1..3) {
        [Console]::WriteLine("BEFORE GIF $index")
        $before = Get-CursorReport
        $gif | Out-Default
        $after = Get-CursorReport
        $start = [regex]::Match($before, '\x1b\[(\d+);(\d+)R')
        $expectedRow = [int]$start.Groups[1].Value + $gif.Height + 1
        # A previous invocation in the same command history can already have supplied
        # the leading blank row. Later GIFs in this sequence must share it exactly.
        $expected = @("`e[$expectedRow;1R")
        if ($index -eq 1) { $expected += "`e[$($expectedRow + 1);1R" }
        [Console]::WriteLine("AFTER GIF $index")
        $report.Consecutive += @{ Index = $index; Before = $before; After = $after; Expected = $expected; Pass = $expected -ccontains $after }
        Save-Report
    }

    [Console]::Write("`e[2J`e[H$Name native Kitty GIF | C=1 | cursor must stay 5,20`e[5;20H")
    $native = ConvertTo-Kitty -Path $Path -Width 12 -ImageId 620 -Animate -Format Rgba -Compress -NoCursorMove -Quiet 0 -Force -ErrorAction Stop
    $report.NativeReplies = Send-NativeAnimation ([string]$native)
    $report.NativeReplyFenced = $report.NativeReplies -match '\x1b\[\?[0-9;]*c$'
    $report.NativeErrors = @([regex]::Matches($report.NativeReplies, '\x1b_G[^;\x1b]*;(?<Message>[^\x1b]+)\x1b\\') | ForEach-Object { $_.Groups['Message'].Value } | Where-Object { $_ -ne 'OK' })
    if (-not $report.NativeReplyFenced) {
        throw 'Native animation timed out without the DA fence; further probes were stopped.'
    }
    foreach ($sample in 1..8) {
        Start-Sleep -Milliseconds 175
        $position = Get-CursorReport
        $report.Native += @{ Sample = $sample; After = $position; Expected = "`e[5;20R"; Pass = $position -ceq "`e[5;20R" }
        Save-Report
    }
    [Console]::Write("`e[10;1HAFTER NATIVE: cursor samples recorded")
    $report.DriftFailures = @($report.Sixel + $report.Bottom + $report.Native + $report.Consecutive | Where-Object { -not $_.Pass }).Count
    $report.NativeReadyForVisual = $true
    # Repeat discovery after the GUI has rendered, to distinguish startup timing
    # from a persistent lack of query support. Never run this concurrently with uploads.
    $null = [Sixel.Terminal.Compatibility]::RefreshTerminalInfo()
    $report.QueryAfterDisplay = @{
        Attempted = [Sixel.Terminal.Compatibility]::RuntimeProbeAttempted
        Cell = [Sixel.Terminal.Compatibility]::GetCellSize()
        Capabilities = [Sixel.Terminal.Compatibility]::GetKittyCapabilities()
        Terminal = [Sixel.Terminal.Compatibility]::GetTerminalInfo()
        PendingInput = [Console]::KeyAvailable
    }
    Save-Report
    # When staged by TerminalCompatibility, keep native animation alive for visual
    # inspection until its controller selects the next stage. Standalone runs exit.
    $controlPath = Join-Path $projectRoot "artifacts/compat-$Name-control.txt"
    while ((Test-Path -LiteralPath $controlPath) -and [IO.File]::ReadAllText($controlPath).Trim() -eq 'gif-drift') {
        Start-Sleep -Milliseconds 150
    }
}
catch { $report.Error = $_.ToString(); $report.ErrorStack = $_.ScriptStackTrace; [Console]::WriteLine($_) }
finally {
    [Console]::Write([Sixel.Protocols.KittyProtocol]::Encode([string[]]@('a=a','i=620','s=1')))
    [Console]::Write("`e[?25h")
    Save-Report
}
