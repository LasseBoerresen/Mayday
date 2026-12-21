#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/claude-stop-gate.ps1.
#
# The hook runs as its own process, as Claude Code runs it, with a fake gate script that exits as the test says. Names
# follow the repo's Given/When/Then convention.

BeforeAll {
    $script:StopGate = Join-Path $PSScriptRoot '..\claude-stop-gate.ps1' | Resolve-Path | Select-Object -ExpandProperty Path

    # Runs powershell on a wrapper script and returns its exit code and combined output.
    function Invoke-Wrapper([string] $Body) {
        $wrapper = Join-Path $TestDrive "wrapper-$([guid]::NewGuid().ToString('N')).ps1"
        Set-Content -Path $wrapper -Value $Body
        # The gate runs Pester with ErrorActionPreference=Stop, which would turn the child's stderr into an exception.
        $ErrorActionPreference = 'Continue'
        $output = '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper 2>&1 | ForEach-Object { "$_" } | Out-String
        [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    }

    # Runs the Stop hook as Claude Code does, as its own process, and returns its exit code and raw stderr. The
    # stderr goes straight to a file, so it holds exactly what Claude Code would read, without PowerShell wrapping.
    function Invoke-StopHook([string] $GateScript) {
        $stdin = Join-Path $TestDrive "stdin-$([guid]::NewGuid().ToString('N')).txt"
        $stdout = Join-Path $TestDrive "stdout-$([guid]::NewGuid().ToString('N')).txt"
        $stderr = Join-Path $TestDrive "stderr-$([guid]::NewGuid().ToString('N')).txt"
        Set-Content -Path $stdin -Value ''
        $process = Start-Process -FilePath powershell -NoNewWindow -Wait -PassThru `
            -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$script:StopGate`"", '-GateScript', "`"$GateScript`"" `
            -RedirectStandardInput $stdin -RedirectStandardOutput $stdout -RedirectStandardError $stderr
        [pscustomobject]@{ ExitCode = $process.ExitCode; Stderr = (Get-Content -Path $stderr -Raw) }
    }
}

Describe 'claude-stop-gate.ps1' {
    BeforeEach {
        $script:FakeGate = Join-Path $TestDrive "fake-gate-$([guid]::NewGuid().ToString('N')).ps1"
    }

    It 'GivenGatePasses_WhenStopHookRuns_ThenExitsZero' {
        # Given
        Set-Content -Path $script:FakeGate -Value 'param($Configuration); exit 0'

        # When
        $result = Invoke-Wrapper "'' | & '$script:StopGate' -GateScript '$script:FakeGate'; exit `$LASTEXITCODE"

        # Then
        $result.ExitCode | Should -Be 0
    }

    It 'GivenGateFails_WhenStopHookRuns_ThenExitsTwoAndReportsGateOutput' {
        # Given
        Set-Content -Path $script:FakeGate -Value 'param($Configuration); Write-Host "boom in tests"; exit 1'

        # When
        $result = Invoke-Wrapper "'' | & '$script:StopGate' -GateScript '$script:FakeGate'; exit `$LASTEXITCODE"

        # Then
        $result.ExitCode | Should -Be 2
        $result.Output | Should -Match 'Local gate failed'
        $result.Output | Should -Match 'boom in tests'
    }

    It 'GivenGateFailsWithHostOutput_WhenStopHookRuns_ThenReportsThatOutputOnStderr' {
        # Given: the gate reports its steps with Write-Host, and Claude Code reads only the hook's stderr
        Set-Content -Path $script:FakeGate -Value 'param($Configuration); Write-Host "== FAILED: boom step"; exit 1'
        $stderr = Join-Path $TestDrive "stderr-$([guid]::NewGuid().ToString('N')).txt"

        # When
        $ErrorActionPreference = 'Continue'
        '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $script:StopGate -GateScript $script:FakeGate 2> $stderr | Out-Null
        $exitCode = $LASTEXITCODE

        # Then
        $exitCode | Should -Be 2
        Get-Content -Path $stderr -Raw | Should -Match '== FAILED: boom step'
    }

    It 'GivenGatePassesWithNativeStderr_WhenStopHookRuns_ThenExitsZero' {
        # Given: like gate.ps1, the gate runs with ErrorActionPreference=Stop and a tool it calls writes to stderr
        Set-Content -Path $script:FakeGate -Value 'param($Configuration); $ErrorActionPreference = ''Stop''; cmd /c "echo tool warning 1>&2"; exit 0'

        # When
        $result = Invoke-StopHook $script:FakeGate

        # Then
        $result.ExitCode | Should -Be 0
    }

    It 'GivenGateFailsWithNativeStderr_WhenStopHookRuns_ThenExitsTwoAndReportsStderrLinesPlainly' {
        # Given
        Set-Content -Path $script:FakeGate -Value 'param($Configuration); $ErrorActionPreference = ''Stop''; cmd /c "echo boom on stderr 1>&2"; exit 1'

        # When
        $result = Invoke-StopHook $script:FakeGate

        # Then: the line arrives as written, not as a five-line PowerShell error record
        $result.ExitCode | Should -Be 2
        $result.Stderr | Should -Match 'boom on stderr'
        $result.Stderr | Should -Not -Match 'NativeCommandError'
    }

    It 'GivenGateThrows_WhenStopHookRuns_ThenExitsTwoAndReportsTheError' {
        # Given
        Set-Content -Path $script:FakeGate -Value 'param($Configuration); throw ''gate crashed'''

        # When
        $result = Invoke-StopHook $script:FakeGate

        # Then: a crashed gate blocks the turn like a failed one; exit 1 would let Claude Code carry on
        $result.ExitCode | Should -Be 2
        $result.Stderr | Should -Match 'gate crashed'
    }

    It 'GivenStopHook_WhenRuns_ThenNeverAsksForThePhysicalTier' {
        # Given: the robot is driven only on push, never on a Claude Code stop
        Set-Content -Path $script:FakeGate -Value 'param($Configuration, [switch] $Physical); if ($Physical) { exit 1 } else { exit 0 }'

        # When
        $result = Invoke-Wrapper "'' | & '$script:StopGate' -GateScript '$script:FakeGate'; exit `$LASTEXITCODE"

        # Then
        $result.ExitCode | Should -Be 0
    }

    It 'GivenGateRunsInDebug_WhenStopHookRuns_ThenPassesDebugConfiguration' {
        # Given
        Set-Content -Path $script:FakeGate -Value 'param($Configuration); if ($Configuration -eq ''Debug'') { exit 0 } else { exit 1 }'

        # When
        $result = Invoke-Wrapper "'' | & '$script:StopGate' -GateScript '$script:FakeGate'; exit `$LASTEXITCODE"

        # Then
        $result.ExitCode | Should -Be 0
    }
}
