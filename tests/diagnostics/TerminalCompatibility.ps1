<#
.SYNOPSIS
Runs an interactive, externally staged image compatibility check.
.DESCRIPTION
Owns terminal input while probing. Writes query replies and cursor reports to JSON.
Change the control file to select a stage; use done to exit. No profile is loaded.
.PARAMETER Name
Unique terminal run name used for the control and report files.
.PARAMETER Directory
Directory for control files, generated test images and reports.
.PARAMETER SkipDiscovery
Skip the module's initial runtime probe to isolate transport/discovery failures.
.PARAMETER DisplayOnly
Skip all capability probes and test display after a transport query failure.
.PARAMETER CellWidth
Explicit measured cell width for a display-only run.
.PARAMETER CellHeight
Explicit measured cell height for a display-only run.
.EXAMPLE
pwsh.exe -NoProfile -File ./tests/diagnostics/TerminalCompatibility.ps1 -Name Contour
.EXAMPLE
Set-Content ./artifacts/compat-Contour-control.txt sixel-scroll
.OUTPUTS
Interactive terminal output and a JSON report.
.NOTES
Use a dedicated terminal. The test deliberately attempts unadvertised protocols.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Name,
    [string]$Directory = (Join-Path $PSScriptRoot '../../artifacts'),
    [switch]$SkipDiscovery,
    [switch]$DisplayOnly,
    [ValidateRange(1, 1000)][int]$CellWidth,
    [ValidateRange(1, 1000)][int]$CellHeight
)
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$Directory = [IO.Path]::GetFullPath($Directory)
Import-Module (Join-Path $projectRoot 'output/Sixel.psd1')
$Host.UI.RawUI.WindowTitle = "Sixel compatibility - $Name"
$controlPath = Join-Path $Directory "compat-$Name-control.txt"
$reportPath = Join-Path $Directory "compat-$Name-report.json"
$report = [ordered]@{ Name = $Name; PowerShell = "$($PSVersionTable.PSVersion)"; Queries = @(); Stages = @() }
$report.OriginalOutputCodePage = [Console]::OutputEncoding.CodePage
# Placeholder text requires a Unicode transport. Keep this explicit in the diagnostic;
# the dependency module must not change its caller's process-wide console encoding.
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$report.OutputCodePage = [Console]::OutputEncoding.CodePage
$report.HostSupportsVirtualTerminal = $Host.UI.SupportsVirtualTerminal
$report.OriginalOutputRendering = $PSStyle.OutputRendering.ToString()
$report.OriginalNoColor = $env:NO_COLOR
# The automation host can inject NO_COLOR=1, which strips placeholder IDs encoded
# as SGR colors. This dedicated visual fixture explicitly tests ANSI presentation.
$PSStyle.OutputRendering = 'Ansi'
$report.OutputRendering = $PSStyle.OutputRendering.ToString()
$alternateScreen = $false

function Invoke-Probe {
    param([string]$Label, [string]$Packet)
    if ([Console]::KeyAvailable) { throw 'Pending terminal input; refusing to consume it.' }
    $modeType = [Sixel.Terminal.Compatibility].Assembly.GetType('Sixel.Terminal.QueryInputMode')
    $mode = [Activator]::CreateInstance($modeType, $true)
    $reply = [Text.StringBuilder]::new()
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try {
        [Console]::Write($Packet + "`e[c")
        [Console]::Out.Flush()
        do {
            if ([Console]::KeyAvailable) {
                [void]$reply.Append([Console]::ReadKey($true).KeyChar)
                if ($reply.ToString() -match '\x1b\[\?[0-9;]*c$') { break }
            }
            else { Start-Sleep -Milliseconds 1 }
        } while ($clock.ElapsedMilliseconds -lt 2000)
    }
    finally { $mode.Dispose() }
    $text = $reply.ToString()
    $report.Queries += @{ Label = $Label; Request = $Packet; Reply = $text; Fenced = $text -match '\x1b\[\?[0-9;]*c$' }
    if ($text -notmatch '\x1b\[\?[0-9;]*c$') { throw "Probe $Label timed out without the DA fence." }
    return $text
}

try {
    if (-not $SkipDiscovery.IsPresent -and -not $DisplayOnly.IsPresent) { $null = [Sixel.Terminal.Compatibility]::RefreshTerminalInfo() }
    if ($CellWidth -and $CellHeight) { [Sixel.Terminal.Compatibility]::SetCellSize($CellWidth, $CellHeight) }
    $report.DisplayOnly = $DisplayOnly.IsPresent
    $report.Terminal = [Sixel.Terminal.Compatibility]::GetTerminalInfo()
    $report.Capabilities = [Sixel.Terminal.Compatibility]::GetKittyCapabilities()
    $cell = [Sixel.Terminal.Compatibility]::GetCellSize()
    $report.Cell = $cell
    $report.Environment = @{ TERM = $env:TERM; TERM_PROGRAM = $env:TERM_PROGRAM; WT_SESSION = [bool]$env:WT_SESSION }
    if (-not $DisplayOnly.IsPresent) {
        $null = Invoke-Probe 'identity-cell' "`e[>q`e[16t`e[14t`e[18t"
        $null = Invoke-Probe 'direct-rgb' ([Sixel.Protocols.KittyProtocol]::Encode([string[]]@('a=q','i=201','f=24','s=1','v=1'), [byte[]]@(255,0,0)))
        foreach ($entry in @('p,U=1,C=1,x=1,y=1,w=1,h=1', 'p,P=1,Q=1,H=1,V=1', 'f,r=1,X=1', 'a', 'c')) {
            $parts = $entry.Split(',')
            $controls = @('a=q','i=202',"e=$($parts[0])") + @($parts | Select-Object -Skip 1)
            $null = Invoke-Probe "feature-$entry" ([Sixel.Protocols.KittyProtocol]::Encode([string[]]$controls))
        }
        foreach ($format in 8,16) {
            $bytes = if ($format -eq 8) { [byte[]]@(1) } else { [byte[]]@(1,255) }
            $null = Invoke-Probe "indexed-$format" ([Sixel.Protocols.KittyProtocol]::Encode([string[]]@('a=q','i=203',"f=$format",'s=1','v=1'), $bytes))
        }
        $writePacket = [Action[string]]{ param($packet) [Console]::Write($packet) }
        $exchange = [Func[string,TimeSpan,string]]{
            param($packet, $timeout)
            $reply = Invoke-Probe 'session-feature' $packet
            return [regex]::Match($reply, '\x1b_G[^\x1b]*\x1b\\').Value
        }
        $session = [Sixel.Protocols.KittySession]::new($writePacket, $exchange)
        try {
            try { $report.SessionQuery = $session.Execute([string[]]@('a=q','i=205','e=p','p=1','U=1')).Message }
            catch { $report.SessionQuery = $_.Exception.Message }
        }
        finally { $session.Dispose() }
        foreach ($medium in 'file','shared') {
            $transfer = if ($medium -eq 'file') { [Sixel.Protocols.KittyTransfer]::CreateTemporaryFile([byte[]]@(255,0,0)) } else { [Sixel.Protocols.KittyTransfer]::CreateSharedMemory([byte[]]@(255,0,0)) }
            try { $null = Invoke-Probe $medium ($transfer.Encode([string[]]@('a=q','i=204','f=24','s=1','v=1'))) }
            finally { $transfer.Dispose() }
        }
    }
    Add-Type -AssemblyName System.Drawing
    foreach ($label in 'A','B') {
        $bitmap = [Drawing.Bitmap]::new($cell.PixelWidth * 12, $cell.PixelHeight * 3 - 1)
        $drawing = [Drawing.Graphics]::FromImage($bitmap)
        $font = [Drawing.Font]::new('Arial',20)
        try {
            $drawing.Clear($(if ($label -eq 'A') { [Drawing.Color]::DarkCyan } else { [Drawing.Color]::DarkMagenta }))
            $drawing.DrawRectangle([Drawing.Pens]::Yellow, 0, 0, $bitmap.Width - 1, $bitmap.Height - 1)
            $drawing.DrawString($label,$font,[Drawing.Brushes]::White,12,4)
            $bitmap.Save((Join-Path $Directory "compat-$Name-$label.png"),[Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $font.Dispose(); $drawing.Dispose(); $bitmap.Dispose() }
    }
    $previous = ''
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalMinutes -lt 45) {
        try {
            $stage = if (Test-Path -LiteralPath $controlPath) { [IO.File]::ReadAllText($controlPath).Trim() } else { 'sixel' }
        }
        catch [IO.IOException] { Start-Sleep -Milliseconds 150; continue }
        # A controller can briefly truncate the file while changing stages.
        if ([string]::IsNullOrWhiteSpace($stage)) { Start-Sleep -Milliseconds 150; continue }
        if ($stage -eq 'done') { break }
        if ($stage -eq $previous) { Start-Sleep -Milliseconds 150; continue }
        $previous = $stage
        if ($stage -match '-alt$' -and -not $alternateScreen) {
            [Console]::Write("`e[?1049h")
            $alternateScreen = $true
        }
        elseif ($stage -notmatch '-alt$' -and $alternateScreen) {
            [Console]::Write("`e[?1049l")
            $alternateScreen = $false
        }
        [Console]::Write("`e_Ga=d,d=A,q=2`e\`e[2J`e[H")
        if ($stage -eq 'gif-drift') {
            & (Join-Path $PSScriptRoot 'GifCursorCheck.ps1') -Name $Name -Path (Join-Path $projectRoot 'artifacts/compat-colour.gif') -CellWidth $cell.PixelWidth -CellHeight $cell.PixelHeight
            $report.Stages += @{ Stage = $stage; Report = "gif-$Name-report.json" }
            $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $reportPath
            continue
        }
        $protocol = switch -Regex ($stage) { '^kitty' { 'KittyGraphicsProtocol' }; '^inline' { 'InlineImageProtocol' }; '^good' { 'GoodImageProtocol' }; '^blocks' { 'Blocks' }; '^braille' { 'Braille' }; default { 'Sixel' } }
        $images = foreach ($label in 'A','B') {
            $imagePath = Join-Path $Directory "compat-$Name-$label.png"
            if ($stage -match '^kitty-no-move') { ConvertTo-Kitty -Path $imagePath -NoCursorMove -Force }
            elseif ($stage -match '^kitty-animation') { ConvertTo-Kitty -Path (Join-Path $projectRoot 'assets/excited.gif') -ImageId $(if ($label -eq 'A') { 310 } else { 311 }) -Width 12 -Height 4 -Animate -Force }
            elseif ($stage -match '^kitty-placeholder') { ConvertTo-Kitty -Path $imagePath -ImageId $(if ($label -eq 'A') { 310 } else { 311 }) -UnicodePlaceholder -Force }
            elseif ($stage -match '^kitty-new') { ConvertTo-Kitty -Path $imagePath -Compress:($stage -match 'compressed') -Force }
            else { ConvertTo-Sixel -Path $imagePath -Protocol $protocol -Force }
        }
        [Console]::WriteLine("$Name | $stage | cell=$($cell.PixelWidth)x$($cell.PixelHeight) | viewport=$([Console]::WindowWidth)x$([Console]::WindowHeight)")
        [Console]::WriteLine("A=$($images[0].Width)x$($images[0].Height) cells | B=$($images[1].Width)x$($images[1].Height) cells")
        if ($stage -match 'scroll') {
            foreach ($index in 1..([Console]::WindowHeight - 4)) { [Console]::WriteLine("filler $index ------------------------") }
        }
        $before = [Sixel.Terminal.Compatibility]::GetControlSequenceResponse('[6n')
        if ($stage -match 'raw') {
            [Console]::Write([string]$images[0]); [Console]::Write('RAW-CURSOR>')
        }
        else {
            & { 'BEFORE A -------------------'; $images[0]; 'BETWEEN A and B ------------'; $images[1]; 'AFTER B --------------------' } | Out-Default
        }
        $after = [Sixel.Terminal.Compatibility]::GetControlSequenceResponse('[6n')
        [Console]::Write('CURSOR> ')
        $report.Stages += @{ Stage = $stage; Before = $before; After = $after; Width = $images[0].Width; Height = $images[0].Height }
        $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $reportPath
    }
}
catch { $report.Error = $_.ToString(); $report.ErrorStack = $_.ScriptStackTrace; [Console]::WriteLine($_) }
finally {
    if ($alternateScreen) { [Console]::Write("`e[?1049l") }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $reportPath
}
