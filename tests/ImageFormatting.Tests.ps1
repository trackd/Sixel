BeforeAll {
    $modulePath = if ($env:SIXEL_TEST_MODULE_PATH) { $env:SIXEL_TEST_MODULE_PATH }
    else { Join-Path $PSScriptRoot '../output/Sixel.psd1' }
    Import-Module $modulePath -ErrorAction Stop
    $imagePath = Join-Path $PSScriptRoot '../assets/cog.png'
    $supportsImageView = $PSVersionTable.PSVersion.Major -ge 7
}

Describe 'Image string presentation' {
    It 'Keeps <Protocol> strings and metadata intact through capture and narrow formatting' -ForEach @(
        @{ Protocol = 'Sixel' }
        @{ Protocol = 'KittyGraphicsProtocol' }
        @{ Protocol = 'InlineImageProtocol' }
        @{ Protocol = 'GoodImageProtocol' }
    ) {
        $image = ConvertTo-Sixel -Path $imagePath -Width 4 -Protocol $Protocol -Force -ErrorAction Stop
        $image.PSObject.BaseObject | Should-HaveType ([string])
        ($image.PSTypeNames -contains 'Sixel.Terminal.Image') | Should-Be $supportsImageView
        $image.Width | Should-Be 4
        $image.Height | Should-BeGreaterThan 0
        $payload = [string]$image
        $payload | Should-NotMatchString '\x1b[78]|\x1bD|\x1b\[\?80'
        $formatted = $image | Out-String -Width 20
        $formatted.Contains($payload) | Should-BeTrue -Because 'formatting must not wrap, truncate or split the image packet'
        $file = Join-Path $TestDrive "$Protocol.txt"
        $image | Set-Content -LiteralPath $file -NoNewline -Encoding UTF8
        Get-Content -LiteralPath $file -Raw -Encoding UTF8 | Should-BeString -CaseSensitive $payload
        [string]$image | Should-BeString -CaseSensitive $payload
    }

    It 'Keeps mixed objects and consecutive images in their own output shapes' {
        $image = ConvertTo-Sixel -Path $imagePath -Width 2 -Protocol Sixel -Force -ErrorAction Stop
        $formatted = @('before'; $image; $image; [pscustomobject]@{ Label = 'after' }) | Out-String -Width 80
        ([regex]::Matches($formatted, [regex]::Escape([string]$image))).Count | Should-Be 2
        $formatted | Should-MatchString 'before'
        $formatted | Should-MatchString 'after'
        $formatted | Should-NotMatchString 'PixelWidth|Sixel.Terminal.Image'
    }

    It 'Leaves explicit Kitty and Good Image operations outside the display view' {
        $defaultKitty = ConvertTo-Kitty -Path $imagePath -Width 2 -Force
        ($defaultKitty.PSTypeNames -contains 'Sixel.Terminal.Image') | Should-Be $supportsImageView
        foreach ($parameters in @(
            @{ Path = $imagePath; NoCursorMove = $true }
            @{ Path = $imagePath; Action = 'Transmit' }
            @{ Command = @('a=p', 'i=42') }
            @{ Path = $imagePath; Tmux = $true }
            @{ Path = $imagePath; UnicodePlaceholder = $true; ImageId = 42 }
        )) {
            $explicit = ConvertTo-Kitty @parameters -Force -ErrorAction Stop
            $explicit.PSTypeNames | Should-NotContainCollection 'Sixel.Terminal.Image'
        }
        $defaultGood = ConvertTo-GoodImage -Path $imagePath -Width 2 -Force
        ($defaultGood.PSTypeNames -contains 'Sixel.Terminal.Image') | Should-Be $supportsImageView
        foreach ($parameters in @(
            @{ Path = $imagePath; NoCursorMove = $true }
            @{ Path = $imagePath; UpdateCursor = $true }
            @{ Path = $imagePath; AutoScroll = $true }
            @{ Path = $imagePath; Name = 'test'; Action = 'Upload' }
            @{ Path = $imagePath; Header = @('u') }
            @{ Name = 'test'; Release = $true }
        )) {
            $explicit = ConvertTo-GoodImage @parameters -Force -ErrorAction Stop
            $explicit.PSTypeNames | Should-NotContainCollection 'Sixel.Terminal.Image'
        }
        $render = ConvertTo-GoodImage -Name test -Render -Width 2 -Height 3 -Force
        ($render.PSTypeNames -contains 'Sixel.Terminal.Image') | Should-Be $supportsImageView
        $render.Height | Should-Be 3
    }

    It 'Does not apply the image view to block or braille text' {
        foreach ($protocol in 'Blocks', 'Braille') {
            $text = ConvertTo-Sixel -Path $imagePath -Width 2 -Protocol $protocol -Force
            $text.PSTypeNames | Should-NotContainCollection 'Sixel.Terminal.Image'
        }
    }

    It 'Carries native scrolling metadata from Good Image generation' {
        $images = @(
            ConvertTo-Sixel -Path $imagePath -Width 2 -Protocol GoodImageProtocol -Force
            ConvertTo-GoodImage -Path $imagePath -Width 2 -Force
            ConvertTo-GoodImage -Path $imagePath -Width 2 -Name preview -Force
            ConvertTo-GoodImage -Name preview -Render -Width 2 -Height 3 -Force
        )
        foreach ($image in $images) {
            $image.PSObject.BaseObject | Should-HaveType ([string])
            if (-not $supportsImageView) {
                $image.PSObject.Properties['ScrollOffset'] | Should-BeNull
                continue
            }
            $image.ScrollOffset | Should-BeGreaterThan 0
            $packet = [string]$image
            $operationStart = $image.ScrollOffset - 7
            $packet.Substring($operationStart, 7) | Should-BeLikeString "`eP!go=[sr]"
            $formatting = [Sixel.Terminal.ImageFormatting]
            $place = $formatting.GetMethod('Place', [System.Reflection.BindingFlags]'Static,NonPublic')
            $display = $place.Invoke($null, @($packet, [int]$image.Height, [int]$image.Height, [int]$image.ScrollOffset))
            $display | Should-MatchString '\x1bP!go=[sr],u,l'
            $display.Length | Should-Be ($packet.Length + 4)
            [string]$image | Should-BeString -CaseSensitive $packet
        }
    }
}
