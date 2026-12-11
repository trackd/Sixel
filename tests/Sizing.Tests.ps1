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
    It 'Preserves native Sixel dimensions when sizes are <Case>' -ForEach @(
        @{
            Case = 'omitted'
            Dimensions = @{}
        }
        @{
            Case = 'zero'
            Dimensions = @{
                Width = 0
                Height = 0
            }
        }
    ) {
        [Sixel.Terminal.Compatibility]::SetCellSize(10, 20)
        $image = ConvertTo-Sixel -Path $imagePath @Dimensions -Protocol Sixel -Force -ErrorAction Stop
        [string]$image | Should-MatchString 'q"1;1;467;474'
        $image.Width | Should-Be 47
        $image.Height | Should-Be 24
    }
    It 'Allows an explicit Width to enlarge the source while preserving its aspect ratio' {
        [Sixel.Terminal.Compatibility]::SetCellSize(10, 20)
        $image = ConvertTo-Sixel -Path $imagePath -Width 60 -Protocol Sixel -Force -ErrorAction Stop
        [string]$image | Should-MatchString 'q"1;1;600;608'
        $image.Width | Should-Be 60
        $image.Height | Should-Be 31
    }
    It 'Uses native terminal rendering without rounded cell upscaling when sizes are omitted' {
        [Sixel.Terminal.Compatibility]::SetCellSize(10, 20)
        $inline = ConvertTo-Sixel -Path $imagePath -Protocol InlineImageProtocol -Force -ErrorAction Stop
        [string]$inline | Should-MatchString 'width=auto;height=auto;preserveAspectRatio=1:'
        $goodImage = ConvertTo-GoodImage -Path $imagePath -Force -ErrorAction Stop
        [string]$goodImage | Should-MatchString ',c=47,r=24,z=0,a=1;!'
    }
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
