[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$TextMateManifest,
    [Parameter(Mandatory)][string]$FullscreenManifest,
    [ValidateSet('SixelFirst', 'ConsumersFirst')][string]$ImportOrder = 'SixelFirst'
)
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$sixelManifest = Join-Path $projectRoot 'output/Sixel.psd1'
if ($ImportOrder -eq 'SixelFirst') { Import-Module $sixelManifest }
Import-Module $TextMateManifest
Import-Module $FullscreenManifest
if ($ImportOrder -eq 'ConsumersFirst') { Import-Module $sixelManifest }
$imagePath = Join-Path $projectRoot 'assets/cog.png'
[Sixel.Terminal.Compatibility]::SetCellSize(10, 20)
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$place = [Sixel.Terminal.ImageFormatting].GetMethod('Place', $flags)
$graphics = [PSTextMate.Terminal.TerminalGraphics]::new($true, 10, 20, $true, $true)
$parsed = 0
foreach ($protocol in 'Sixel', 'KittyGraphicsProtocol', 'InlineImageProtocol', 'GoodImageProtocol') {
    $image = ConvertTo-Sixel -Path $imagePath -Width 4 -Protocol $protocol -Force -ErrorAction Stop
    foreach ($text in @([string]$image, $place.Invoke($null, @([string]$image, [int]$image.Height, 24)))) {
        $document = [PSTextMate.Terminal.VT]::Parse($text, $graphics)
        $images = $document.Images.ToArray()
        if ($images.Count -ne 1) { throw "TextMate did not retain one $protocol image ($($images.Count))." }
        if ($images[0].Image.Payload.ToString() -cne [string]$image) { throw "TextMate changed the $protocol payload." }
        if ($images[0].Image.Width -ne $image.Width -or $images[0].Image.Height -ne $image.Height) {
            throw "TextMate changed the $protocol dimensions."
        }
        $parsed++
    }
}

# Exercise Out-Page's raw-string and already-started mixed-object formatter paths.
# This child has redirected output: neither run should take over a real terminal.
$originalOutput = [Console]::Out
$captured = [IO.StringWriter]::new()
try {
    [Console]::SetOut($captured)
    @($image; 'after-raw-image') | Out-Page
    @([pscustomobject]@{ Label = 'before-image' }; $image; 'after-mixed-image') | Out-Page
}
finally { [Console]::SetOut($originalOutput) }
if (-not $captured.ToString().Contains('after-raw-image') -or -not $captured.ToString().Contains('after-mixed-image')) {
    throw 'Out-Page lost output following an image.'
}

# Use the actual ImagePreview.Load path, which opens a nested Sixel pipeline in
# the caller's runspace and consumes BaseObject plus Height without formatting.
[Sixel.Terminal.Compatibility]::SetCellSize(8, 16)
$previewType = [fullscreen.Files.ImagePreview]
$presenter = $previewType.GetProperty('SixelPresenter', $flags)
$saved = $presenter.GetValue($null)
$preview = [fullscreen.Files.ImagePreview]::new($imagePath, 'integration')
$preview.Protocol = [fullscreen.Media.ImageProtocol]::Sixel
try {
    $presenter.SetValue($null, $true)
    $notice = $previewType.GetMethod('Load', [Reflection.BindingFlags]'Instance,NonPublic').Invoke($preview, @(4, 4))
    if ($notice) { throw "Fullscreen rejected the Sixel dependency output: $notice" }
    $payload = $previewType.GetProperty('Payload', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($preview)
    if (-not $payload.StartsWith("$([char]27)P") -or -not $payload.EndsWith("$([char]27)\")) {
        throw 'Fullscreen did not receive an unwrapped Sixel DCS.'
    }
    if ($payload -match '\x1b[78]|\x1bD|\x1b\[\?') { throw 'Fullscreen received display wrappers.' }
}
finally {
    $presenter.SetValue($null, $saved)
    $preview.Dispose()
}
@{
    ImportOrder = $ImportOrder
    TextMateParsedImages = $parsed
    OutPageRawAndMixed = $true
    FullscreenPreview = $true
    ProbeAttempted = [Sixel.Terminal.Compatibility]::RuntimeProbeAttempted
} | ConvertTo-Json -Compress
