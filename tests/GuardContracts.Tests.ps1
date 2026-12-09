BeforeAll {
    $modulePath = if ($env:SIXEL_TEST_MODULE_PATH) {
        $env:SIXEL_TEST_MODULE_PATH
    }
    else {
        Join-Path $PSScriptRoot '../output/Sixel.psd1'
    }
    Import-Module $modulePath -ErrorAction Stop
    $write = [Action[string]]{ throw 'Unexpected terminal write.' }
    $exchange = [Func[string, timespan, string]]{ throw 'Unexpected terminal exchange.' }
}

Describe 'Cross-framework protocol guard contracts' {
    It 'Preserves <Case> exception identity and details' -ForEach @(
        @{ Case = 'NullWriter'; ExceptionType = 'System.ArgumentNullException'; ParameterName = 'writer' }
        @{ Case = 'NullControl'; ExceptionType = 'System.ArgumentNullException'; ParameterName = 'control' }
        @{ Case = 'NullHeaders'; ExceptionType = 'System.ArgumentNullException'; ParameterName = 'headers' }
        @{ Case = 'NullRender'; ExceptionType = 'System.ArgumentNullException'; ParameterName = 'render' }
        @{ Case = 'NullBody'; ExceptionType = 'System.ArgumentNullException'; ParameterName = 'data' }
        @{ Case = 'NullPayload'; ExceptionType = 'System.ArgumentNullException'; ParameterName = 'payload' }
        @{ Case = 'NullTransfer'; ExceptionType = 'System.ArgumentNullException'; ParameterName = 'transfer' }
        @{ Case = 'ZeroImageId'; ExceptionType = 'System.ArgumentOutOfRangeException'; ParameterName = 'imageId' }
        @{ Case = 'LargePlacementId'; ExceptionType = 'System.ArgumentOutOfRangeException'; ParameterName = 'placementId' }
        @{ Case = 'DisposedKittySession'; ExceptionType = 'System.ObjectDisposedException'; ObjectName = 'KittySession' }
        @{ Case = 'DisposedGoodImageSession'; ExceptionType = 'System.ObjectDisposedException'; ObjectName = 'GoodImageSession' }
        @{ Case = 'DisposedTransfer'; ExceptionType = 'System.ObjectDisposedException'; ObjectName = 'KittyTransfer' }
        @{ Case = 'DuplicateControl'; ExceptionType = 'System.ArgumentException'; ParameterName = 'control' }
    ) {
        $caught = $null
        $resource = $null
        try {
            $null = switch ($Case) {
                'NullWriter' { [Sixel.Protocols.KittyProtocol]::WriteTo($null, [string[]]@('a=p', 'i=1')) }
                'NullControl' { [Sixel.Protocols.KittyProtocol]::Encode($null) }
                'NullHeaders' { [Sixel.Protocols.GoodImageProtocol]::Encode($null) }
                'NullRender' { [Sixel.Protocols.GoodImageProtocol]::Render('image', $null) }
                'NullBody' { [Sixel.Protocols.GoodImageProtocol]::Upload('image', $null) }
                'NullPayload' { [Sixel.Protocols.KittyTransfer]::CreateTemporaryFile($null) }
                'NullTransfer' {
                    $resource = [Sixel.Protocols.KittySession]::new($write, $exchange)
                    $resource.ExecuteTransfer([string[]]@('a=T'), $null)
                }
                'ZeroImageId' { [Sixel.Protocols.KittyPlaceholder]::Encode(0, 0, 1, 1) }
                'LargePlacementId' { [Sixel.Protocols.KittyPlaceholder]::Encode(1, 0x1000000, 1, 1) }
                'DisposedKittySession' {
                    $resource = [Sixel.Protocols.KittySession]::new($write, $exchange)
                    $resource.Dispose()
                    $resource.Execute([string[]]@('a=p', 'i=1'))
                }
                'DisposedGoodImageSession' {
                    $resource = [Sixel.Protocols.GoodImageSession]::new($write, $exchange)
                    $resource.Dispose()
                    $resource.QueryLimits()
                }
                'DisposedTransfer' {
                    $resource = [Sixel.Protocols.KittyTransfer]::CreateTemporaryFile([byte[]](1))
                    $resource.Dispose()
                    $resource.Encode([string[]]@('a=T', 'f=100'))
                }
                'DuplicateControl' { [Sixel.Protocols.KittyProtocol]::Encode([string[]]@('a=p', 'i=1', 'i=2')) }
            }
        }
        catch {
            $caught = $_.Exception
            while ($caught.InnerException) {
                $caught = $caught.InnerException
            }
        }
        finally {
            if ($resource) {
                $resource.Dispose()
            }
        }
        $caught | Should -Not -BeNullOrEmpty
        $caught.GetType().FullName | Should -Be $ExceptionType
        if ($caught -is [ObjectDisposedException]) {
            $caught.ObjectName | Should -Be $ObjectName
            $expected = [ObjectDisposedException]::new($ObjectName)
        }
        elseif ($caught -is [ArgumentOutOfRangeException]) {
            $caught.ParamName | Should -Be $ParameterName
            $caught.ActualValue | Should -BeNullOrEmpty
            $expected = [ArgumentOutOfRangeException]::new($ParameterName)
        }
        elseif ($caught -is [ArgumentNullException]) {
            $caught.ParamName | Should -Be $ParameterName
            $expected = [ArgumentNullException]::new($ParameterName)
        }
        else {
            $caught.ParamName | Should -Be $ParameterName
            $expected = [ArgumentException]::new('Invalid, duplicate, or encoder-owned control: i=2', $ParameterName)
        }
        $caught.Message | Should -Be $expected.Message
    }
}
