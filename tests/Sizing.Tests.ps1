BeforeAll {
    $modulePath = if ($env:SIXEL_TEST_MODULE_PATH) { $env:SIXEL_TEST_MODULE_PATH }
    else { Join-Path $PSScriptRoot '../output/Sixel.psd1' }
    Import-Module $modulePath -ErrorAction Stop
    $imagePath = Join-Path $PSScriptRoot '../assets/cog.png'
    $savedMetrics = [Sixel.Terminal.Compatibility]::GetCellSize()
}
AfterAll {
    [Sixel.Terminal.Compatibility]::SetCellSize($savedMetrics.PixelWidth, $savedMetrics.PixelHeight)
}
Describe 'Output object cell dimensions' {
    It 'Matches the Sixel raster at <CellWidth>x<CellHeight> cells' -ForEach @(
        @{ CellWidth = 11; CellHeight = 23 }
        @{ CellWidth = 10; CellHeight = 20 }
        @{ CellWidth = 9; CellHeight = 17 }
    ) {
        [Sixel.Terminal.Compatibility]::SetCellSize($CellWidth, $CellHeight)
        $image = ConvertTo-Sixel -Path $imagePath -Width 7 -Height 3 -Protocol Sixel -Force -ErrorAction Stop
        $raster = [regex]::Match([string]$image, 'q"1;1;(?<Width>\d+);(?<Height>\d+)')
        $raster.Success | Should-BeTrue
        $pixelWidth = [int]$raster.Groups['Width'].Value
        $pixelHeight = [int]$raster.Groups['Height'].Value
        $occupiedPixelHeight = [Math]::Ceiling($pixelHeight / 6.0) * 6
        $image.Width | Should-Be ([int][Math]::Ceiling($pixelWidth / [double]$CellWidth))
        $image.Height | Should-Be ([int][Math]::Ceiling($occupiedPixelHeight / [double]$CellHeight))
        $image.Width | Should-BeLessThanOrEqual 7
        $image.Height | Should-BeLessThanOrEqual 3
    }
    It 'Rejects negative cell constraints instead of treating them as unlimited' {
        { ConvertTo-Sixel -Path $imagePath -Width -1 -Force -ErrorAction Stop } | Should-Throw
        { ConvertTo-Sixel -Path $imagePath -Height -1 -Force -ErrorAction Stop } | Should-Throw
    }
}
