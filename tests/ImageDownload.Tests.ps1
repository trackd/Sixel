Describe 'Image URL pipeline cancellation' {
    BeforeAll {
        $modulePath = Join-Path $PSScriptRoot '../output/Sixel.psd1'
    }

    It 'Cancels a pending <CommandName> download on <Reason>' -ForEach @(
        foreach ($commandName in 'ConvertTo-Sixel', 'ConvertTo-SixelGif', 'ConvertTo-Kitty', 'ConvertTo-GoodImage') {
            foreach ($reason in 'Stop', 'Timeout') {
                @{ CommandName = $commandName; Reason = $reason }
            }
        }
    ) {
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $pipeline = [powershell]::Create()
        $connection = $null
        try {
            $listener.Start()
            $port = $listener.LocalEndpoint.Port
            $null = $pipeline.AddScript({
                param($modulePath, $commandName, $port, $reason)
                Import-Module $modulePath -ErrorAction Stop
                $timeout = if ($reason -eq 'Timeout') { 1 } else { 30 }
                & $commandName -Url "http://127.0.0.1:$port/image.png" -Force -Timeout ([timespan]::FromSeconds($timeout)) -ErrorAction Stop
            }).AddArgument($modulePath).AddArgument($CommandName).AddArgument($port).AddArgument($Reason)
            $accepted = $listener.AcceptTcpClientAsync()
            $invocation = $pipeline.BeginInvoke()
            $accepted.Wait(5000) | Should-BeTrue -Because 'the cmdlet must start the loopback download'
            $connection = $accepted.GetAwaiter().GetResult()
            $wire = $connection.GetStream()
            $headers = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`nContent-Length: 100`r`nConnection: close`r`n`r`nx")
            $wire.Write($headers, 0, $headers.Length)
            $wire.Flush()

            if ($Reason -eq 'Stop') {
                $stopping = $pipeline.BeginStop($null, $null)
                $stopping.AsyncWaitHandle.WaitOne(5000) | Should-BeTrue -Because 'pipeline stop must cancel the download instead of waiting 30 seconds'
                $pipeline.EndStop($stopping)
                $pipeline.InvocationStateInfo.State.ToString() | Should-Be 'Stopped'
                { $pipeline.EndInvoke($invocation) } | Should-Throw -ExceptionMessage '*pipeline has been stopped*'
            }
            else {
                $invocation.AsyncWaitHandle.WaitOne(5000) | Should-BeTrue -Because 'timeout must cover a stalled response body'
                { $pipeline.EndInvoke($invocation) } | Should-Throw -ExceptionMessage '*did not complete within*'
                $pipeline.InvocationStateInfo.State.ToString() | Should-Be 'Failed'
                $record = $pipeline.InvocationStateInfo.Reason.ErrorRecord
                $record.Exception | Should-HaveType ([TimeoutException])
                $record.CategoryInfo.Category.ToString() | Should-Be 'OperationTimeout'
            }
        }
        finally {
            if ($connection) { $connection.Dispose() }
            $listener.Stop()
            $pipeline.Dispose()
        }
    }
}
