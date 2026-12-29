#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/gate.ps1 without -Physical, and its default clear-to-move check.
#
# Each test gets a scratch git repository and runs the gate through a wrapper script, in this session (ScriptTestSupport.ps1);
# a few run it in a child PowerShell, as the hooks do. The build and test steps are replaced with commands that append
# to a log, so nothing compiles and the log shows which steps ran, in order (GateTestSupport.ps1). The -Physical tests
# are in GatePhysical.Tests.ps1 and GatePhysicalCoverage.Tests.ps1, so the parallel runner runs them beside these.
# Names follow the repo's Given/When/Then convention.

BeforeAll {
    . (Join-Path $PSScriptRoot 'GateTestSupport.ps1')

    # The results of one slow test, as dotnet test and pester-parallel.ps1 write them.
    $script:SlowTrx = '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' +
        '<UnitTestResult testName="Walks" duration="00:00:02" outcome="Passed" /></Results></TestRun>'
    $script:SlowPester = '[ { "File": "scripts/Tests/A.Tests.ps1", "Test": "A.slow", "Seconds": 3, "Passed": true } ]'

    # What the gate wrote to the timing history of $script:Repo.
    function Get-TimingRecords {
        Get-Content (Join-Path $script:Repo '.git/gate-timings/history.jsonl') | ForEach-Object { $_ | ConvertFrom-Json }
    }
}

Describe 'gate.ps1' {
    BeforeEach {
        $script:Repo = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
        New-Item -ItemType Directory -Path $script:Repo | Out-Null
        git -C $script:Repo init -q
        Set-Content -Path (Join-Path $script:Repo 'Code.cs') -Value 'class A {}'
        Set-Content -Path (Join-Path $script:Repo 'Notes.md') -Value 'notes'
    }

    It 'GivenGitHookEnvironmentForAnotherRepo_WhenRun_ThenGatesRepoRootAndHidesItFromSteps' {
        # Given: git runs hooks of a linked worktree with GIT_DIR set to an absolute path, here another repository
        $other = Join-Path $TestDrive "other-$([guid]::NewGuid().ToString('N'))"
        git init -q $other
        $otherGitDir = Join-Path $other '.git'
        $test = 'param($p, $c) Add-Content -Path ''LOG'' -Value "git_dir=$env:GIT_DIR"'.Replace('LOG', $script:Log)

        # When
        $result = Invoke-Wrapper @"
`$env:GIT_DIR = '$otherGitDir'
& '$script:Gate' -RepoRoot '$script:Repo' -TestProjects 'Only/OnlyTests.csproj' -BuildCommand { } -TestCommand { $test } -ScriptTestCommand { }
exit `$LASTEXITCODE
"@ -InProcess

        # Then: the gate remembers its pass in RepoRoot's repository, and steps (which create scratch repositories
        # of their own) do not inherit a GIT_DIR that would point their git commands at another repository
        $result.ExitCode | Should -Be 0
        Join-Path $script:Repo '.git/gate-passed-Release' | Should -Exist
        Join-Path $otherGitDir 'gate-passed-Release' | Should -Not -Exist
        Get-Steps | Should -Be @('git_dir=')
    }

    It 'GivenPassingBuildAndTests_WhenRun_ThenExitsZeroAndRunsBuildBeforeTests' {
        # When: in its own process, as the Stop hook runs it
        $result = Invoke-Gate -InProcess

        # Then
        $result.ExitCode | Should -Be 0
        Get-Steps | Should -Be @('build Release', 'test Release')
    }

    It 'GivenGatePassedOnUnchangedTree_WhenRunAgain_ThenSkipsBuildAndTests' {
        # Given
        Invoke-Gate | Out-Null

        # When
        $result = Invoke-Gate

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'already passed'
        Get-Steps | Should -Be @('build Release', 'test Release')
    }

    It 'GivenGatePassedOnUnchangedTree_WhenForced_ThenRunsAgain' {
        # Given
        Invoke-Gate | Out-Null

        # When
        Invoke-Gate -Force | Out-Null

        # Then
        Get-Steps | Should -HaveCount 4
    }

    It 'GivenGatePassed_WhenCodeFileChanges_ThenRunsAgain' {
        # Given
        Invoke-Gate | Out-Null
        Add-Content -Path (Join-Path $script:Repo 'Code.cs') -Value 'class B {}'

        # When
        Invoke-Gate | Out-Null

        # Then
        Get-Steps | Should -HaveCount 4
    }

    It 'GivenGatePassed_WhenNewUntrackedCodeFileAppears_ThenRunsAgain' {
        # Given
        Invoke-Gate | Out-Null
        Set-Content -Path (Join-Path $script:Repo 'New.cs') -Value 'class C {}'

        # When
        Invoke-Gate | Out-Null

        # Then
        Get-Steps | Should -HaveCount 4
    }

    It 'GivenGatePassed_WhenClaudeSettingsChange_ThenRunsAgainBecauseTheyHoldHooks' {
        # Given: pre-push counts .claude/ as code, so a remembered pass must not cover a change there
        $settings = Join-Path $script:Repo '.claude/settings.json'
        New-Item -ItemType Directory -Path (Split-Path $settings) | Out-Null
        Set-Content -Path $settings -Value '{}'
        Invoke-Gate | Out-Null
        Set-Content -Path $settings -Value '{ "hooks": {} }'

        # When
        Invoke-Gate | Out-Null

        # Then
        Get-Steps | Should -HaveCount 4
    }

    It 'GivenGatePassed_WhenOnlyMarkdownChanges_ThenSkips' {
        # Given
        Invoke-Gate | Out-Null
        Add-Content -Path (Join-Path $script:Repo 'Notes.md') -Value 'more notes'

        # When
        $result = Invoke-Gate

        # Then
        $result.Output | Should -Match 'already passed'
        Get-Steps | Should -HaveCount 2
    }

    It 'GivenGatePassedInDebug_WhenRunInRelease_ThenRunsBecausePassesAreRememberedPerConfiguration' {
        # Given
        Invoke-Gate -Configuration Debug | Out-Null

        # When
        Invoke-Gate -Configuration Release | Out-Null

        # Then
        Get-Steps | Should -Be @('build Debug', 'test Debug', 'build Release', 'test Release')
    }

    It 'GivenFailingBuild_WhenRun_ThenExitsWithItsCodeAndSkipsTests' {
        # When
        $result = Invoke-Gate -Build 'param($c) Add-Content -Path ''LOG'' -Value "build"; cmd /c exit 3' -InProcess

        # Then
        $result.ExitCode | Should -Be 3
        Get-Steps | Should -Be @('build')
    }

    It 'GivenFailingTests_WhenRun_ThenExitsNonZero' {
        # When
        $result = Invoke-Gate -Test 'param($p, $c) cmd /c exit 1'

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'FAILED'
    }

    It 'GivenSeveralTestProjectsAndTheFirstFails_WhenRun_ThenRunsEveryProjectAndFailsNamingIt' {
        # When
        $result = Invoke-Gate -Projects 'A/ATests.csproj', 'B/BTests.csproj' `
            -Test 'param($p, $c) Add-Content -Path ''LOG'' -Value "test $p $c"; if ($p -like ''A/*'') { cmd /c exit 1 }'

        # Then
        $result.ExitCode | Should -Not -Be 0
        Get-Steps | Should -Be @('build Release', 'test A/ATests.csproj Release', 'test B/BTests.csproj Release')
        $result.Output | Should -Match 'Failed in: A/ATests\.csproj'
        $result.Output | Should -Not -Match 'FAILED.*B/BTests'
    }

    It 'GivenSeveralTestProjectsThatPass_WhenRun_ThenRunsEachWithItsProject' {
        # When
        $result = Invoke-Gate -Projects 'A/ATests.csproj', 'B/BTests.csproj' `
            -Test 'param($p, $c) Add-Content -Path ''LOG'' -Value "test $p $c"'

        # Then
        $result.ExitCode | Should -Be 0
        Get-Steps | Should -Be @('build Release', 'test A/ATests.csproj Release', 'test B/BTests.csproj Release')
    }

    It 'GivenFailedRun_WhenRerunOnUnchangedTree_ThenDoesNotSkip' {
        # Given
        Invoke-Gate -Test 'param($p, $c) cmd /c exit 1' | Out-Null

        # When
        $result = Invoke-Gate

        # Then
        $result.ExitCode | Should -Be 0
        Get-Steps | Should -Be @('build Release', 'build Release', 'test Release')
    }

    It 'GivenEnvironmentSaysRobotClearToMove_WhenRun_ThenTestsSeeRobotNotClearToMove' {
        # Given
        $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = 'True'
        try {
            # When
            Invoke-Gate -Test 'param($p, $c) Add-Content -Path ''LOG'' -Value "robot=$env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE"' | Out-Null
        }
        finally { Remove-Item Env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE }

        # Then
        Get-Steps | Should -Contain 'robot=False'
    }

    It 'GivenDefaultTestCommand_WhenInspected_ThenExcludesPhysicalAndManualTiers' {
        # Given: the user secrets can say the robot is connected, which overrides the forced environment variable,
        # so the filter is what keeps the gate off the robot. The default is a parameter value, read from the script.
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Gate, [ref]$null, [ref]$null)
        $testCommand = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'TestCommand' }

        # When
        $default = $testCommand.DefaultValue.Extent.Text

        # Then
        $default | Should -Match 'Tier!=Physical'
        $default | Should -Match 'Tier!=Manual'
        $default | Should -Match 'Quarantine!=true'
    }

    It 'GivenQuarantinedSwitch_WhenInspected_ThenItsRunExcludesPhysicalAndManualTiers' {
        # Given: the -Quarantined report runs every quarantined test in one process; with the flag set by the operator
        # (or by user secrets, which override the forced environment) physical tests in it would drive the robot
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Gate, [ref]$null, [ref]$null)
        $block = $ast.FindAll({ param($node)
                $node -is [System.Management.Automation.Language.IfStatementAst] -and
                $node.Clauses[0].Item1.Extent.Text -ceq '$Quarantined' }, $true) | Select-Object -First 1

        # When
        $text = $block.Extent.Text

        # Then
        $text | Should -Match "--filter 'Quarantine=true&Tier!=Physical&Tier!=Manual'"
    }

    It 'GivenFailingScriptTests_WhenRun_ThenExitsNonZero' {
        # Given
        $body = @"
& '$script:Gate' -RepoRoot '$script:Repo' -BuildCommand { } -TestCommand { } -ScriptTestCommand { cmd /c exit 1 }
exit `$LASTEXITCODE
"@
        # When
        $result = Invoke-Wrapper $body

        # Then
        $result.ExitCode | Should -Be 1
    }

    It 'GivenResultsOfAnEarlierRun_WhenTheBuildFails_ThenRecordsTheFailedStepAndNoTest' {
        # Given: the slow tests an earlier run left behind, which this run, failing before its tests, never ran
        $old = (Get-Date).AddMinutes(-5)
        $results = Join-Path $script:Repo '.git/gate-results'
        New-Item -ItemType Directory -Path (Join-Path $results 'turn-end') | Out-Null
        foreach ($file in @{ 'turn-end/OnlyTests.trx' = $script:SlowTrx; 'pester-times.json' = $script:SlowPester }.GetEnumerator()) {
            $path = Join-Path $results $file.Key
            Set-Content -Path $path -Value $file.Value
            (Get-Item $path).LastWriteTime = $old
        }

        # When
        $result = Invoke-Gate -Build 'cmd /c exit 1'

        # Then
        $result.ExitCode | Should -Be 1
        Get-TimingRecords | ForEach-Object { "$($_.Kind) $($_.Name) $($_.Passed)" } | Should -Be 'step Build (Release) False'
    }

    It 'GivenSlowTestsInThisRun_WhenRun_ThenRecordsItsStepsProjectsAndSlowTests' {
        # Given
        $trx = Join-Path $TestDrive 'slow.trx'
        $pester = Join-Path $TestDrive 'slow.json'
        Set-Content -Path $trx -Value $script:SlowTrx
        Set-Content -Path $pester -Value $script:SlowPester

        # When
        $result = Invoke-Wrapper @"
& '$script:Gate' -RepoRoot '$script:Repo' -TestProjects 'Only/OnlyTests.csproj' -BuildCommand { } -TestCommand {
    param(`$Project, `$Configuration, `$ResultsFile)
    New-Item -ItemType Directory -Force -Path (Split-Path `$ResultsFile) | Out-Null
    Get-Content '$trx' | Set-Content `$ResultsFile
} -ScriptTestCommand { Get-Content '$pester' | Set-Content '$script:Repo/.git/gate-results/pester-times.json' }
exit `$LASTEXITCODE
"@

        # Then
        $result.ExitCode | Should -Be 0
        Get-TimingRecords | ForEach-Object { "$($_.Gate): $($_.Kind) $($_.Name)" } | Should -Be @(
            'turn-end gate: step Build (Release)', 'turn-end gate: project OnlyTests',
            'turn-end gate: step Tests, quarantined excluded (Release)', 'turn-end gate: step Script tests (Pester)',
            'turn-end gate: test OnlyTests/Walks', 'turn-end gate: test Pester/A.Tests.ps1/A.slow')
        Join-Path $script:Repo '.git/gate-timings/dashboard.html' | Should -Exist
    }

    It 'GivenTheTimesCannotBeRecorded_WhenRun_ThenSaysSoAndStillPasses' {
        # Given: a file where the history's folder belongs
        Set-Content -Path (Join-Path $script:Repo '.git/gate-timings') -Value 'in the way'

        # When
        $result = Invoke-Gate

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Test times not recorded'
    }

    It 'GivenTheDefaultTestCommand_WhenRun_ThenHasDotnetWriteItsResultsWhereTheGateReadsThem' {
        # When: a function takes dotnet's place and only logs its arguments
        $result = Invoke-Wrapper @"
function dotnet { Add-Content -Path '$script:Log' -Value "`$args"; `$global:LASTEXITCODE = 0 }
& '$script:Gate' -RepoRoot '$script:Repo' -TestProjects 'Only/OnlyTests.csproj' -BuildCommand { } -ScriptTestCommand { }
exit `$LASTEXITCODE
"@

        # Then
        $result.ExitCode | Should -Be 0
        "$(Get-Steps)" | Should -Match 'trx;LogFileName=OnlyTests\.trx'
        "$(Get-Steps)" | Should -Match '--results-directory \S*[\\/]gate-results[\\/]turn-end'
    }

    It 'GivenAFailingPesterTestInEitherFolder_WhenRunWithTheDefaultScriptTestCommand_ThenFailsNamingIt' {
        # Given: the repository's parallel runner, a passing file in scripts/Tests and a failing one in
        # quality-gates/Tests
        New-Item -ItemType Directory -Force -Path (Join-Path $script:Repo 'scripts/Tests'), (Join-Path $script:Repo 'quality-gates/Tests') | Out-Null
        Copy-Item (Join-Path $PSScriptRoot '..\pester-parallel.ps1') (Join-Path $script:Repo 'scripts')
        Set-Content -Path (Join-Path $script:Repo 'scripts/Tests/Passing.Tests.ps1') -Value "Describe 'Passing' { It 'Passes' { 1 | Should -Be 1 } }"
        Set-Content -Path (Join-Path $script:Repo 'quality-gates/Tests/Failing.Tests.ps1') -Value "Describe 'Failing' { It 'Fails' { 1 | Should -Be 2 } }"

        # When
        $result = Invoke-Wrapper @"
& '$script:Gate' -RepoRoot '$script:Repo' -TestProjects 'Only/OnlyTests.csproj' -BuildCommand { } -TestCommand { }
exit `$LASTEXITCODE
"@

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match '== Pester: 2 files, 2 tests, 1 failed'
        $result.Output | Should -Match 'FAILED quality-gates/Tests/Failing\.Tests\.ps1: Failing\.Fails'
        $result.Output | Should -Match '== FAILED: Script tests \(Pester\)'
        # and its tests' times are where the gate reads them
        Join-Path $script:Repo '.git/gate-results/pester-times.json' | Should -Exist
    }
}

Describe 'gate.ps1 default clear-to-move check' {
    BeforeAll {
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Gate, [ref]$null, [ref]$null)
        $parameter = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'ClearToMoveCommand' }
        $script:ClearToMove = $parameter.DefaultValue.ScriptBlock.GetScriptBlock()
    }

    BeforeEach {
        $script:Root = Join-Path $TestDrive "root-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Force -Path (Join-Path $script:Root 'TestSupport') | Out-Null
        Set-Content -Path (Join-Path $script:Root 'TestSupport/TestSupport.csproj') -Value '<Project><PropertyGroup><UserSecretsId>abc-123</UserSecretsId></PropertyGroup></Project>'
        $script:OldAppData = $env:APPDATA
        $env:APPDATA = Join-Path $TestDrive "appdata-$([guid]::NewGuid().ToString('N'))"
        $script:Secrets = Join-Path $env:APPDATA 'Microsoft/UserSecrets/abc-123/secrets.json'
        New-Item -ItemType Directory -Force -Path (Split-Path $script:Secrets) | Out-Null
    }

    AfterEach {
        $env:APPDATA = $script:OldAppData
        Remove-Item Env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE -ErrorAction SilentlyContinue
    }

    It 'GivenSecretIsJsonTrueWithTrailingComma_WhenChecked_ThenReturnsTrue' {
        # Given: the configuration reader accepts trailing commas, and the owner's secrets file has one
        Set-Content -Path $script:Secrets -Value "{`n  `"MAYDAY_ROBOT_IS_CLEAR_TO_MOVE`" : true,`n  `"MAYDAY_HUMAN_IS_PRESENT`" : false,`n}"

        # When / Then
        & $script:ClearToMove $script:Root | Should -BeExactly 'True'
    }

    It 'GivenSecretIsFalseAndEnvironmentTrue_WhenChecked_ThenTheSecretWinsAsInTheTests' {
        # Given
        Set-Content -Path $script:Secrets -Value '{ "MAYDAY_ROBOT_IS_CLEAR_TO_MOVE": false }'
        $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = 'True'

        # When / Then
        & $script:ClearToMove $script:Root | Should -BeExactly 'False'
    }

    It 'GivenNoSecretAndEnvironmentTrue_WhenChecked_ThenReturnsTheEnvironment' {
        # Given
        Set-Content -Path $script:Secrets -Value '{ "MAYDAY_HUMAN_IS_PRESENT": false }'
        $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = 'True'

        # When / Then
        & $script:ClearToMove $script:Root | Should -BeExactly 'True'
    }

    It 'GivenOnlyTheOldConnectedKey_WhenChecked_ThenReturnsNothing' {
        # Given
        Set-Content -Path $script:Secrets -Value '{ "MAYDAY_ROBOT_IS_CONNECTED": true }'

        # When / Then
        & $script:ClearToMove $script:Root | Should -BeNullOrEmpty
    }
}
