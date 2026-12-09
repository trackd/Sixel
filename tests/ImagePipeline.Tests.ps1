BeforeAll {
    $modulePath = if ($env:SIXEL_TEST_MODULE_PATH) {
        [IO.Path]::GetFullPath($env:SIXEL_TEST_MODULE_PATH)
    }
    else {
        [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../output/Sixel.psd1'))
    }
    Import-Module $modulePath -ErrorAction Stop
    Add-Type -Path (Join-Path $PSScriptRoot 'fixtures/ImageInputStream.cs')
    $imagePaths = @(
        [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../assets/cog.png'))
        [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../assets/Chibi_Avatar.png'))
    )
    $savedMetrics = [Sixel.Terminal.Compatibility]::GetCellSize()
    [Sixel.Terminal.Compatibility]::SetCellSize(10, 20)

    function Assert-ImageOutput {
        param($Actual, $Expected)
        $Actual.GetType().FullName | Should -Be $Expected.GetType().FullName
        foreach ($name in 'Width', 'Height', 'PixelWidth', 'PixelHeight', 'Name', 'ImageId') {
            if ($Expected.PSObject.Properties[$name]) {
                $Actual.PSObject.Properties.Name | Should -Contain $name
                $Actual.$name | Should -Be $Expected.$name
            }
        }
        if ($Expected -is [Sixel.Terminal.Models.SixelGif]) {
            $Actual.FrameCount | Should -Be $Expected.FrameCount
            $Actual.Delay | Should -Be $Expected.Delay
            $Actual.LoopCount | Should -Be $Expected.LoopCount
            foreach ($name in 'Sixel', 'Delays', 'HasTransparency') {
                $property = $Expected.GetType().GetProperty($name, [Reflection.BindingFlags]'Instance,NonPublic')
                ($property.GetValue($Actual) -join "`0") | Should -Be ($property.GetValue($Expected) -join "`0")
            }
        }
        else {
            [string]$Actual | Should -Be ([string]$Expected)
        }
    }

    function Get-ImageTestParameters {
        param([string]$CommandName)
        $parameters = @{ Width = 1; Force = $true; ErrorAction = 'Stop' }
        if ($CommandName -eq 'ConvertTo-Sixel') {
            $parameters.Protocol = 'Sixel'
        }
        $parameters
    }

    function Send-ImageTestResponse {
        param($Connection, [byte[]]$Bytes, [string]$Cookie)
        $wire = $Connection.GetStream()
        $wire.ReadTimeout = 5000
        $request = [Text.StringBuilder]::new()
        while (-not $request.ToString().EndsWith("`r`n`r`n")) {
            $next = $wire.ReadByte()
            if ($next -lt 0) {
                throw 'HTTP client disconnected before sending request headers.'
            }
            $null = $request.Append([char]$next)
        }
        $cookieHeader = if ($Cookie) { "Set-Cookie: $Cookie; Path=/`r`n" } else { '' }
        $header = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`nContent-Type: image/png`r`nContent-Length: $($Bytes.Length)`r`n${cookieHeader}Connection: close`r`n`r`n")
        $wire.Write($header, 0, $header.Length)
        $wire.Write($Bytes, 0, $Bytes.Length)
        $wire.Flush()
        $request.ToString()
    }
}

AfterAll {
    [Sixel.Terminal.Compatibility]::SetCellSize($savedMetrics.PixelWidth, $savedMetrics.PixelHeight)
}

Describe 'Image converter pipeline compatibility' {
    It 'Preserves ordered <Route> pipeline input for <CommandName>' -ForEach @(
        foreach ($commandName in 'ConvertTo-Sixel', 'ConvertTo-SixelGif', 'ConvertTo-Kitty', 'ConvertTo-GoodImage') {
            foreach ($route in 'FileInfo', 'Path', 'FullName') {
                @{ CommandName = $commandName; Route = $route }
            }
        }
        foreach ($commandName in 'ConvertTo-Sixel', 'ConvertTo-SixelGif') {
            foreach ($route in 'Stream', 'NonSeekableStream', 'StringPath', 'Base64', 'DataUri', 'StreamProperty', 'RawContentStream', 'FileStream', 'InputStream', 'ContentStream') {
                @{ CommandName = $commandName; Route = $route }
            }
        }
    ) {
        $parameters = Get-ImageTestParameters $CommandName
        $expected = @($imagePaths | ForEach-Object { & $CommandName -Path $_ @parameters })
        $streams = [Collections.Generic.List[IO.Stream]]::new()
        try {
            $records = @(foreach ($path in $imagePaths) {
                switch ($Route) {
                    'FileInfo' { Get-Item -LiteralPath $path }
                    'Path' { [pscustomobject]@{ Path = $path } }
                    'FullName' { [pscustomobject]@{ FullName = $path } }
                    'StringPath' { $path }
                    'Base64' { [Convert]::ToBase64String([IO.File]::ReadAllBytes($path)) }
                    'DataUri' { 'data:image/png;base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($path)) }
                    default {
                        $stream = [Sixel.Tests.ImageInputStream]::new([IO.File]::ReadAllBytes($path), $Route -ne 'NonSeekableStream')
                        $streams.Add($stream)
                        if ($Route -ne 'NonSeekableStream') {
                            $stream.Position = 5
                        }
                        if ($Route -in 'Stream', 'NonSeekableStream') {
                            $stream
                        }
                        else {
                            $property = if ($Route -eq 'StreamProperty') { 'Stream' } else { $Route }
                            [pscustomobject]@{ $property = $stream }
                        }
                    }
                }
            })
            $actual = @($records | & $CommandName @parameters)
            $actual.Count | Should -Be 2
            for ($index = 0; $index -lt $expected.Count; $index++) {
                Assert-ImageOutput $actual[$index] $expected[$index]
            }
            foreach ($stream in $streams) {
                $stream.CanRead | Should -BeTrue
            }
        }
        finally {
            foreach ($stream in $streams) {
                $stream.Dispose()
            }
        }
    }

    It 'Preserves rejection of unsupported <Route> pipeline input for <CommandName>' -ForEach @(
        foreach ($commandName in 'ConvertTo-Kitty', 'ConvertTo-GoodImage') {
            foreach ($route in 'StringPath', 'Base64', 'Uri', 'Stream', 'StreamProperty') {
                @{ CommandName = $commandName; Route = $route }
            }
        }
    ) {
        $parameters = Get-ImageTestParameters $CommandName
        $parameters.ErrorAction = 'SilentlyContinue'
        $stream = [IO.MemoryStream]::new([IO.File]::ReadAllBytes($imagePaths[0]), $false)
        try {
            $record = switch ($Route) {
                'StringPath' { $imagePaths[0] }
                'Base64' { [Convert]::ToBase64String([IO.File]::ReadAllBytes($imagePaths[0])) }
                'Uri' { [uri]'http://127.0.0.1:1/not-requested.png' }
                'Stream' { $stream }
                'StreamProperty' { [pscustomobject]@{ Stream = $stream } }
            }
            $bindingErrors = @()
            $actual = @($record | & $CommandName @parameters -ErrorVariable bindingErrors)
            $actual.Count | Should -Be 0
            $bindingErrors.Count | Should -Be 1
            $bindingErrors[0].FullyQualifiedErrorId | Should -BeLike 'InputObjectNotBound,*'
            $stream.CanRead | Should -BeTrue
        }
        finally {
            $stream.Dispose()
        }
    }

    It 'Continues after a bad pipeline record and honors ErrorAction Stop for <CommandName>' -ForEach @(
        @{ CommandName = 'ConvertTo-Sixel' }
        @{ CommandName = 'ConvertTo-SixelGif' }
        @{ CommandName = 'ConvertTo-Kitty' }
        @{ CommandName = 'ConvertTo-GoodImage' }
    ) {
        $parameters = Get-ImageTestParameters $CommandName
        $expected = & $CommandName -Path $imagePaths[0] @parameters
        $parameters.ErrorAction = 'SilentlyContinue'
        $badPath = Join-Path $TestDrive 'invalid.png'
        [IO.File]::WriteAllBytes($badPath, [byte[]](1, 2, 3))
        $records = @(
            [pscustomobject]@{ FullName = $badPath }
            Get-Item -LiteralPath $imagePaths[0]
        )
        $conversionErrors = @()
        $actual = @($records | & $CommandName @parameters -ErrorVariable conversionErrors)
        $conversionErrors.Count | Should -Be 1
        $actual.Count | Should -Be 1
        Assert-ImageOutput $actual[0] $expected
        $parameters.ErrorAction = 'Stop'
        $emitted = [Collections.Generic.List[object]]::new()
        { $records | & $CommandName @parameters | ForEach-Object { $emitted.Add($_) } } | Should -Throw
        $emitted.Count | Should -Be 0
        $exclusive = [IO.File]::Open($badPath, 'Open', 'ReadWrite', 'None')
        $exclusive.Dispose()
    }

    It 'Preserves <Route> HTTP input for <CommandName>' -ForEach @(
        foreach ($commandName in 'ConvertTo-Sixel', 'ConvertTo-SixelGif', 'ConvertTo-Kitty', 'ConvertTo-GoodImage') {
            @{ CommandName = $commandName; Route = 'NamedUrl' }
        }
        foreach ($commandName in 'ConvertTo-Sixel', 'ConvertTo-SixelGif') {
            foreach ($route in 'Uri', 'UrlProperty', 'UriProperty', 'WebResponse') {
                @{ CommandName = $commandName; Route = $route }
            }
        }
    ) {
        $parameters = Get-ImageTestParameters $CommandName
        $expected = & $CommandName -Path $imagePaths[0] @parameters
        $bytes = [IO.File]::ReadAllBytes($imagePaths[0])
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $pipeline = [powershell]::Create()
        $connection = $null
        try {
            $listener.Start()
            $accepted = $listener.AcceptTcpClientAsync()
            $null = $pipeline.AddScript({
                param($modulePath, $commandName, $route, $port, $parameters)
                Import-Module $modulePath -ErrorAction Stop
                [Sixel.Terminal.Compatibility]::SetCellSize(10, 20)
                $url = [uri]"http://127.0.0.1:$port/image.png"
                switch ($route) {
                    'NamedUrl' { & $commandName -Url $url @parameters }
                    'Uri' { $url | & $commandName @parameters }
                    'UrlProperty' { [pscustomobject]@{ Url = $url } | & $commandName @parameters }
                    'UriProperty' { [pscustomobject]@{ Uri = $url } | & $commandName @parameters }
                    'WebResponse' {
                        $response = Invoke-WebRequest -Uri $url -UseBasicParsing -ErrorAction Stop
                        $response | & $commandName @parameters
                        if (-not $response.RawContentStream.CanRead) {
                            throw 'The converter closed the web response stream.'
                        }
                    }
                }
            }).AddArgument($modulePath).AddArgument($CommandName).AddArgument($Route).AddArgument($listener.LocalEndpoint.Port).AddArgument($parameters)
            $invocation = $pipeline.BeginInvoke()
            $accepted.Wait(5000) | Should -BeTrue -Because 'the accepted input route must make an HTTP request'
            $connection = $accepted.GetAwaiter().GetResult()
            $null = Send-ImageTestResponse -Connection $connection -Bytes $bytes
            $invocation.AsyncWaitHandle.WaitOne(10000) | Should -BeTrue
            $actual = @($pipeline.EndInvoke($invocation))
            $pipeline.Streams.Error.Count | Should -Be 0
            $actual.Count | Should -Be 1
            Assert-ImageOutput $actual[0] $expected
        }
        finally {
            if ($connection) {
                $connection.Dispose()
            }
            $listener.Stop()
            $pipeline.Stop()
            $pipeline.Dispose()
        }
    }

    It 'Keeps Sixel and SixelGif HTTP cookies isolated while retaining each command session' {
        $bytes = [IO.File]::ReadAllBytes($imagePaths[0])
        $cookie = 'SixelPipeline' + [guid]::NewGuid().ToString('N') + '=retained'
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        try {
            $listener.Start()
            $requestNumber = 0
            foreach ($commandName in 'ConvertTo-Sixel', 'ConvertTo-SixelGif', 'ConvertTo-Sixel') {
                $pipeline = [powershell]::Create()
                $connection = $null
                try {
                    $parameters = Get-ImageTestParameters $commandName
                    $expected = & $commandName -Path $imagePaths[0] @parameters
                    $accepted = $listener.AcceptTcpClientAsync()
                    $null = $pipeline.AddScript({
                        param($modulePath, $commandName, $port, $parameters)
                        Import-Module $modulePath -ErrorAction Stop
                        [Sixel.Terminal.Compatibility]::SetCellSize(10, 20)
                        & $commandName -Url "http://127.0.0.1:$port/image.png" @parameters
                    }).AddArgument($modulePath).AddArgument($commandName).AddArgument($listener.LocalEndpoint.Port).AddArgument($parameters)
                    $invocation = $pipeline.BeginInvoke()
                    $accepted.Wait(5000) | Should -BeTrue
                    $connection = $accepted.GetAwaiter().GetResult()
                    $request = Send-ImageTestResponse -Connection $connection -Bytes $bytes -Cookie $cookie
                    if ($requestNumber -lt 2) {
                        $request | Should -Not -Match ([regex]::Escape($cookie))
                    }
                    else {
                        $request | Should -Match ([regex]::Escape($cookie))
                    }
                    $invocation.AsyncWaitHandle.WaitOne(10000) | Should -BeTrue
                    $actual = @($pipeline.EndInvoke($invocation))
                    $pipeline.Streams.Error.Count | Should -Be 0
                    $actual.Count | Should -Be 1
                    Assert-ImageOutput $actual[0] $expected
                    $requestNumber++
                }
                finally {
                    if ($connection) {
                        $connection.Dispose()
                    }
                    $pipeline.Stop()
                    $pipeline.Dispose()
                }
            }
        }
        finally {
            $listener.Stop()
        }
    }
}
