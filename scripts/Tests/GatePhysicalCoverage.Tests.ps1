#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/gate.ps1 -Physical: the passes it remembers, its coverage step, and what it never does without
# -Physical.
#
# Each test gets a scratch git repository and runs the gate through a wrapper script, in this session (ScriptTestSupport.ps1);
# a few run it in a child PowerShell, as the pre-push hook does. The build is replaced with a command that appends to a
# log, and the robot's tests are listed and run by fakes that log every run and report as a scenario says
# (GateTestSupport.ps1), so nothing compiles and nothing moves. Names follow the repo's Given/When/Then convention.

BeforeAll {
    . (Join-Path $PSScriptRoot 'GateTestSupport.ps1')
}

Describe 'gate.ps1 -Physical' {
    BeforeEach {
        $script:Repo = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
        New-Item -ItemType Directory -Path $script:Repo | Out-Null
        git -C $script:Repo init -q
        Set-Content -Path (Join-Path $script:Repo 'Code.cs') -Value 'class A {}'
    }

    It 'GivenPhysicalPassRemembered_WhenTheRatchetNowFailsOnTheUnchangedTree_ThenFailsAnyway' {
        # Given: an uncommitted quarantine passes the ratchet, which reads commits only, and the pass is remembered
        Invoke-PhysicalGate | Out-Null

        # When: the quarantine is committed, which changes no file in the working tree
        $result = Invoke-PhysicalGate -Ratchet 'Write-Host "Quarantine ratchet: X is now quarantined"; $global:LASTEXITCODE = 1'

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'X is now quarantined'
    }

    It 'GivenPhysicalPassOnUnchangedTree_WhenRunAgain_ThenDoesNotDriveTheRobotAgain' {
        # Given
        Invoke-PhysicalGate | Out-Null

        # When
        $result = Invoke-PhysicalGate

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'already passed'
        Get-Runs | Should -HaveCount 4
    }

    It 'GivenPhysicalPassRemembered_WhenTheMergeBaseWithOriginMasterChanges_ThenRunsAgainOnTheUnchangedTree' {
        # Given: two commits, origin/master at the first, and a physical pass
        $git = { $ErrorActionPreference = 'Continue'; git -C $script:Repo -c user.name=t -c user.email=t@t @args 2>&1 | Out-Null }
        & $git add -A
        & $git commit -q -m first
        & $git update-ref refs/remotes/origin/master HEAD
        Set-Content -Path (Join-Path $script:Repo 'More.cs') -Value 'class B {}'
        & $git add -A
        & $git commit -q -m second
        Invoke-PhysicalGate | Out-Null

        # When: origin/master moves to the branch's commit, so the coverage baseline is another commit
        & $git update-ref refs/remotes/origin/master HEAD
        $result = Invoke-PhysicalGate

        # Then
        $result.Output | Should -Not -Match 'already passed'
        Get-Runs | Should -HaveCount 8
    }

    It 'GivenReportModePhysicalPassOnUnchangedTree_WhenRunInEnforceMode_ThenRunsAgainSoTheRatchetIsEnforced' {
        # Given: a physical pass in Report mode, where coverage violations never fail
        Invoke-PhysicalGate | Out-Null

        # When: pre-push runs the gate in Enforce mode on the same tree
        $result = Invoke-PhysicalGate -GateArguments '-CoverageMode Enforce'

        # Then
        $result.Output | Should -Not -Match 'already passed'
        Get-Runs | Should -HaveCount 8
    }

    It 'GivenHardwareFreePassOnUnchangedTree_WhenRunPhysical_ThenRunsBecauseThePassesAreKeptApart' {
        # Given
        Invoke-Gate | Out-Null

        # When
        Invoke-PhysicalGate | Out-Null

        # Then
        Get-Runs | Should -HaveCount 4
    }

    It 'GivenOperatorSetClearToMoveInEnvironment_WhenRun_ThenTestsSeeItUnchanged' {
        # When
        Invoke-PhysicalGate -Prelude '$env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = ''True''' | Out-Null

        # Then
        Get-Steps | Where-Object { $_ -like 'run *' } | ForEach-Object { $_ | Should -Match 'robot=True$' }
    }

    It 'GivenRunsThatAreAndAreNotQuarantined_WhenRun_ThenOnlyThoseNotQuarantinedCollectCoverage' {
        # When
        $result = Invoke-PhysicalGate

        # Then: a quarantined run fails by design, so its coverage would never be used
        $result.ExitCode | Should -Be 0
        Get-Steps | Where-Object { $_ -like 'run *' } | ForEach-Object { ($_ -split ' ')[1] + ' ' + (($_ -split 'coverage=')[1] -split ' ')[0] } |
            Should -Be @("$script:HardwareFree True", "$script:QuarantinedHardwareFree False",
                'FullyQualifiedName=T.Bus.Moves True', 'FullyQualifiedName=T.Leg.Transform False')
    }

    It 'GivenTestRuns_WhenRun_ThenReportsCoverageLastWithEveryRunItsFolderAndKind' {
        # Given: the fake coverage command logs every run it receives
        $coverage = 'param($r, $d, $runs) foreach ($run in $runs) { Add-Content -Path ''LOG'' -Value "coverage $($run.Name)|$($run.Physical)|$($run.Quarantined)|$(Split-Path -Leaf $run.Folder)|$(Split-Path -Leaf $d)" }'

        # When
        $result = Invoke-PhysicalGate -Coverage $coverage

        # Then: each run's folder holds its results, and the summary is the last thing the gate prints before passing
        $result.ExitCode | Should -Be 0
        Get-Steps | Where-Object { $_ -like 'coverage *' } | Should -Be @(
            'coverage Hardware-free tests in Only/OnlyTests.csproj|False|False|run-0|gate-results'
            'coverage Quarantined hardware-free tests in Only/OnlyTests.csproj|False|True|run-1|gate-results'
            'coverage Physical test T.Bus.Moves|True|False|run-2|gate-results'
            'coverage Quarantined physical test T.Leg.Transform|True|True|run-3|gate-results'
        )
        (Get-Steps)[-1] | Should -BeLike 'coverage *'
        $steps = @(Get-Steps)
        [array]::IndexOf($steps, 'script tests') | Should -BeLessThan ([array]::IndexOf($steps, ($steps -like 'coverage *')[0]))
        [array]::IndexOf($steps, 'script tests') | Should -BeGreaterOrEqual 0
        $result.Output | Should -Match '== Coverage report \(Release\)'
    }

    It 'GivenNoCoverageMode_WhenRun_ThenAsksTheCoverageCommandForReportModeAndTheConfiguration' {
        # When
        $result = Invoke-PhysicalGate -Coverage 'param($r, $d, $runs, $mode, $c) Add-Content -Path ''LOG'' -Value "coverage $mode $c"'

        # Then: report only until pre-push enforces (ADR 0018)
        $result.ExitCode | Should -Be 0
        Get-Steps | Where-Object { $_ -like 'coverage *' } | Should -Be @('coverage Report Release')
    }

    It 'GivenEnforceModeAndAViolation_WhenRun_ThenFailsAfterTheEnforcingCoverageStep' {
        # Given: a coverage command that finds a violation, which fails only when enforcing
        $coverage = 'param($r, $d, $runs, $mode) Write-Host "Generic/Text.cs:5  uncovered changed line"; $global:LASTEXITCODE = [int] ($mode -eq ''Enforce'')'

        # When
        $result = Invoke-PhysicalGate -Coverage $coverage -GateArguments '-CoverageMode Enforce'

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match '== FAILED: Coverage ratchet, enforcing \(Release\)'
        $result.Output | Should -Not -Match 'Gate \(Release\) passed'
    }

    It 'GivenReportModeAndAViolation_WhenRun_ThenPasses' {
        # Given
        $coverage = 'param($r, $d, $runs, $mode) Write-Host "Generic/Text.cs:5  uncovered changed line"; $global:LASTEXITCODE = [int] ($mode -eq ''Enforce'')'

        # When
        $result = Invoke-PhysicalGate -Coverage $coverage -GateArguments '-CoverageMode Report'

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Generic/Text.cs:5  uncovered changed line'
    }

    It 'GivenDefaultCoverageCommand_WhenInspected_ThenChecksTheRatchetInTheGivenModeAndConfiguration' {
        # Given
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Gate, [ref]$null, [ref]$null)
        $parameter = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'CoverageCommand' }

        # When
        $default = $parameter.DefaultValue.Extent.Text

        # Then
        $default | Should -Match 'Invoke-CoverageCheck -RepoRoot \$RepoRoot -ResultsDir \$ResultsDir -Runs \$Runs -Mode \$Mode -Configuration \$Configuration'
    }

    It 'GivenCoverageReportPrintsUncoveredLines_WhenRun_ThenThePushStillPasses' {
        # When: coverage is report only
        $result = Invoke-PhysicalGate -Coverage 'Write-Host "Generic/Text.cs:5 uncovered"; $global:LASTEXITCODE = 0'

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Generic/Text.cs:5 uncovered'
        $result.Output | Should -Match 'passed'
    }

    It 'GivenCoverageReportCannotBeProduced_WhenRun_ThenFailsSayingWhy' {
        # When: a run left no coverage report, so covered code would look uncovered
        $result = Invoke-PhysicalGate -Coverage 'throw ''Physical test T.Bus.Moves: found 0 coverage reports'''

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'coverage report could not be produced: Physical test T.Bus.Moves'
    }

    It 'GivenFailingPhysicalTest_WhenRun_ThenFailsBeforeReportingCoverage' {
        # Given
        $scenario = New-Scenario
        $scenario.runs['FullyQualifiedName=T.Bus.Moves'] = @(New-Result 'T.Bus.Moves' 'Failed')

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then: coverage is only ever read from runs that passed
        $result.ExitCode | Should -Not -Be 0
        Get-Steps | Where-Object { $_ -like 'coverage *' } | Should -BeNullOrEmpty
    }

    It 'GivenDefaultTestRunCommand_WhenInspected_ThenCollectsCoverageOnlyWhenAskedAndThroughTheOneRunsettings' {
        # Given
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Gate, [ref]$null, [ref]$null)
        $parameter = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'TestRunCommand' }

        # When
        $default = $parameter.DefaultValue.Extent.Text

        # Then
        $default | Should -Match "if \(\`$Coverage\) \{ '--settings', 'coverage\.runsettings', '--collect', 'XPlat Code Coverage' \}"
    }

    It 'GivenRunWithoutPhysical_WhenRun_ThenNeverListsOrRunsPhysicalTests' {
        # When
        $result = Invoke-Gate

        # Then: the hardware-free gate still uses its own test command only
        $result.ExitCode | Should -Be 0
        Get-Runs | Should -BeNullOrEmpty
    }

    It 'GivenRunWithoutPhysical_WhenRun_ThenNeverCollectsOrReportsCoverage' {
        # When: the Stop hook's gate, with a coverage command that would log
        $result = Invoke-Wrapper @"
& '$script:Gate' -RepoRoot '$script:Repo' -TestProjects 'Only/OnlyTests.csproj' -BuildCommand { } -ScriptTestCommand { } ``
    -TestCommand { param(`$p, `$c) Add-Content -Path '$script:Log' -Value "test `$p" } ``
    -CoverageCommand { Add-Content -Path '$script:Log' -Value 'coverage' }
exit `$LASTEXITCODE
"@

        # Then
        $result.ExitCode | Should -Be 0
        Get-Steps | Should -Be @('test Only/OnlyTests.csproj')
    }

    It 'GivenDefaultTestCommand_WhenInspected_ThenCollectsNoCoverage' {
        # Given
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Gate, [ref]$null, [ref]$null)
        $parameter = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'TestCommand' }

        # When / Then: coverage runs at pre-push only (ADR 0018)
        $parameter.DefaultValue.Extent.Text | Should -Not -Match 'collect|runsettings'
    }
}
