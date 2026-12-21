#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/Tests/ScriptTestSupport.ps1, the helpers the script tests run scripts and copy fixtures with.
# Names follow the repo's Given/When/Then convention.

BeforeAll {
    . (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')

    function New-Script([string] $Body) {
        $path = Join-Path $TestDrive "script-$([guid]::NewGuid().ToString('N')).ps1"
        Set-Content -Path $path -Value $Body
        $path
    }
}

Describe 'Invoke-InSession' {
    It 'GivenAScriptThatWritesOnEveryStreamAndExits_WhenInvoked_ThenReturnsItsExitCodeAndEveryLine' {
        # Given
        $script = New-Script @'
param([string] $Name, [switch] $Loud)
Write-Output "output $Name"
Write-Host "host $Loud"
Write-Warning 'warning'
cmd /c "echo native error 1>&2"
exit 7
'@

        # When
        $result = Invoke-InSession $script @{ Name = 'leg'; Loud = $true }

        # Then: the exit ends only the script, and the caller's session goes on
        $result.ExitCode | Should -Be 7
        $result.Output | Should -Match 'output leg'
        $result.Output | Should -Match 'host True'
        $result.Output | Should -Match 'warning'
        $result.Output | Should -Match 'native error'
    }

    It 'GivenAScriptThatThrows_WhenInvoked_ThenExitCodeIsOneWithItsMessage' {
        # Given
        $script = New-Script "`$ErrorActionPreference = 'Stop'; throw 'broken leg'"

        # When
        $result = Invoke-InSession $script

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'broken leg'
    }

    It 'GivenAScriptThatChangesLocationAndEnvironment_WhenInvoked_ThenBothAreRestored' {
        # Given
        $env:SCRIPT_TEST_SUPPORT_KEPT = 'before'
        $script = New-Script @"
Set-Location '$TestDrive'
`$env:SCRIPT_TEST_SUPPORT_KEPT = 'changed'
`$env:SCRIPT_TEST_SUPPORT_ADDED = 'added'
Remove-Item Env:PATHEXT
exit 0
"@
        $location = (Get-Location).ProviderPath
        $pathext = $env:PATHEXT

        try {
            # When
            Invoke-InSession $script | Out-Null

            # Then
            (Get-Location).ProviderPath | Should -Be $location
            $env:SCRIPT_TEST_SUPPORT_KEPT | Should -Be 'before'
            Test-Path Env:SCRIPT_TEST_SUPPORT_ADDED | Should -BeFalse
            $env:PATHEXT | Should -Be $pathext
        }
        finally {
            Remove-Item Env:SCRIPT_TEST_SUPPORT_KEPT, Env:SCRIPT_TEST_SUPPORT_ADDED -ErrorAction SilentlyContinue
        }
    }
}

Describe 'Copy-Fixture' {
    It 'GivenAGitRepository_WhenCopied_ThenTheCopyIsTheSameRepositoryWithEveryFile' {
        # Given
        $source = Join-Path $TestDrive 'source'
        New-Item -ItemType Directory -Path (Join-Path $source 'Empty'), (Join-Path $source 'Deep/Er') -Force | Out-Null
        Set-Content -Path (Join-Path $source 'Deep/Er/Leg.cs') -Value 'class Leg {}'
        git -C $source init -q
        git -C $source -c user.name=t -c user.email=t@t add Deep
        git -C $source -c user.name=t -c user.email=t@t commit -q -m base

        # When
        $copy = Copy-Fixture $source (Join-Path $TestDrive 'copy')

        # Then
        $copy | Should -Be (Join-Path $TestDrive 'copy')
        Get-Content (Join-Path $copy 'Deep/Er/Leg.cs') | Should -Be 'class Leg {}'
        Join-Path $copy 'Empty' | Should -Exist
        git -C $copy rev-parse HEAD | Should -Be (git -C $source rev-parse HEAD)
        git -C $copy status --porcelain | Should -BeNullOrEmpty
    }
}
