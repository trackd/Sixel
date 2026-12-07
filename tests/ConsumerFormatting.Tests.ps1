# Optional tests against real consumer modules. Ordinary CI has no dependency on
# sibling repositories; local integration runs supply freshly built manifests.
Describe 'TextMate and Fullscreen image integration' -Tag 'ModuleIntegration' {
    It 'Preserves dependency output with import order <ImportOrder>' -ForEach @(
        @{ ImportOrder = 'SixelFirst' }
        @{ ImportOrder = 'ConsumersFirst' }
    ) {
        if ($PSVersionTable.PSVersion -lt [version]'7.6' -or -not $env:SIXEL_TEST_TEXTMATE_MANIFEST -or -not $env:SIXEL_TEST_FULLSCREEN_MANIFEST) {
            Set-ItResult -Skipped -Because 'Set consumer manifest paths to run the real module integration checks.'
            return
        }
        $fixture = Join-Path $PSScriptRoot 'fixtures/ConsumerFormatting.ps1'
        $executable = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
        $output = & $executable -NoProfile -NonInteractive -File $fixture -TextMateManifest $env:SIXEL_TEST_TEXTMATE_MANIFEST -FullscreenManifest $env:SIXEL_TEST_FULLSCREEN_MANIFEST -ImportOrder $ImportOrder 2>&1
        $LASTEXITCODE | Should -Be 0 -Because ($output -join [Environment]::NewLine)
        $result = ($output -join [Environment]::NewLine) | ConvertFrom-Json
        $result.TextMateParsedImages | Should -Be 8
        $result.OutPageRawAndMixed | Should -BeTrue
        $result.FullscreenPreview | Should -BeTrue
        $result.ProbeAttempted | Should -BeFalse
    }
}
