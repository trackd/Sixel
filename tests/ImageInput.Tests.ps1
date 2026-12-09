BeforeAll {
    $modulePath = if ($env:SIXEL_TEST_MODULE_PATH) {
        $env:SIXEL_TEST_MODULE_PATH
    }
    else {
        Join-Path $PSScriptRoot '../output/Sixel.psd1'
    }
    Import-Module $modulePath -ErrorAction Stop
    $imagePath = Join-Path $PSScriptRoot '../assets/cog.png'
    $imageBytes = [IO.File]::ReadAllBytes($imagePath)
}

Describe 'Shared image input handling' {
    It 'Preserves <CommandName> output and caller ownership for <Source>' -ForEach @(
        foreach ($commandName in 'ConvertTo-Sixel', 'ConvertTo-SixelGif', 'ConvertTo-Kitty', 'ConvertTo-GoodImage') {
            foreach ($source in 'Stream', 'Base64') {
                @{ CommandName = $commandName; Source = $source }
            }
        }
    ) {
        $expected = & $CommandName -Path $imagePath -Width 1 -Force -ErrorAction Stop
        $parameters = @{ Width = 1; Force = $true; ErrorAction = 'Stop' }
        $stream = [IO.MemoryStream]::new($imageBytes, $false)
        try {
            if ($Source -eq 'Stream') {
                $stream.Position = 5
                $parameters.Stream = $stream
            }
            else {
                $parameterName = if ($CommandName -in 'ConvertTo-Sixel', 'ConvertTo-SixelGif') {
                    'InputObject'
                }
                else {
                    'Base64'
                }
                $parameters[$parameterName] = [Convert]::ToBase64String($imageBytes)
            }
            $actual = & $CommandName @parameters
            $actual.Width | Should -Be $expected.Width
            $actual.Height | Should -Be $expected.Height
            if ($CommandName -eq 'ConvertTo-SixelGif') {
                $actual.FrameCount | Should -Be $expected.FrameCount
                $actual.Delay | Should -Be $expected.Delay
                $frames = $actual.GetType().GetProperty('Sixel', [Reflection.BindingFlags]'Instance,NonPublic')
                ($frames.GetValue($actual) -join '') | Should -Be ($frames.GetValue($expected) -join '')
            }
            else {
                [string]$actual | Should -Be ([string]$expected)
            }
            $stream.CanRead | Should -BeTrue
        }
        finally {
            $stream.Dispose()
        }
    }

    It 'Preserves <CommandName> error contracts and releases only owned inputs' -ForEach @(
        @{ CommandName = 'ConvertTo-Sixel'; ErrorId = 'ConvertSixelCmdlet'; Category = 'InvalidData' }
        @{ CommandName = 'ConvertTo-SixelGif'; ErrorId = 'ConvertSixelGifCmdlet'; Category = 'InvalidData' }
        @{ CommandName = 'ConvertTo-Kitty'; ErrorId = 'ConvertKittyCmdlet'; Category = 'InvalidData' }
        @{ CommandName = 'ConvertTo-GoodImage'; ErrorId = 'ConvertGoodImageCmdlet'; Category = 'InvalidData' }
    ) {
        $invalidPath = Join-Path $TestDrive 'invalid.png'
        [IO.File]::WriteAllBytes($invalidPath, [byte[]](1, 2, 3))
        $stream = [IO.MemoryStream]::new([byte[]](1, 2, 3))
        try {
            foreach ($parameters in @(@{ Stream = $stream }, @{ Path = $invalidPath })) {
                $conversionErrors = @()
                $actual = & $CommandName @parameters -Force -ErrorAction SilentlyContinue -ErrorVariable conversionErrors
                $actual | Should -BeNullOrEmpty
                $conversionErrors.Count | Should -Be 1
                $conversionErrors[0].FullyQualifiedErrorId | Should -Be "$ErrorId,Sixel.Cmdlet.$ErrorId"
                $conversionErrors[0].CategoryInfo.Category.ToString() | Should -Be $Category
            }
            $stream.CanRead | Should -BeTrue
            $exclusive = [IO.File]::Open($invalidPath, 'Open', 'ReadWrite', 'None')
            $exclusive.Dispose()
        }
        finally {
            $stream.Dispose()
        }
    }
}
