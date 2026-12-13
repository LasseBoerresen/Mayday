#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/coverage-stability.ps1.
#
# The script runs in a child PowerShell, because it calls `exit`, against a scratch git repository. Its build is
# replaced by a command that logs, and its test runs by a fake that logs each call and writes a TRX file and a coverlet
# report as a scenario says for that run: which lines of Generic/Text.cs it covered and whether the cadence test
# passed. Names follow the repo's Given/When/Then convention.

BeforeAll {
    $script:Script = Join-Path $PSScriptRoot '..\coverage-stability.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:Cadence = 'RobotDomainTests.Unit.Time.PeriodicSchedulerCadenceTests.GivenTheRealClockAnd20MsPeriod_When100PeriodsRun_ThenMeanIsWithin1PercentAnd99PercentAreWithin1Ms'

    $script:FakeRun = Join-Path $TestDrive 'fake-run.ps1'
    Set-Content -Path $script:FakeRun -Value @'
param($Project, $Configuration, $Filter, $ResultsFile, $Coverage, $Scenario, $Log, $Root)
$run = [int] ([regex]::Match($ResultsFile, 'run-(\d+)').Groups[1].Value)
Add-Content -Path $Log -Value "run $run $Project filter=$Filter coverage=$Coverage robot=$env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE"
$scenarioData = (Get-Content -Path $Scenario -Raw | ConvertFrom-Json).runs[$run]
$folder = Split-Path $ResultsFile
New-Item -ItemType Directory -Force -Path $folder | Out-Null
if (-not $scenarioData.noCoverage) {
New-Item -ItemType Directory -Force -Path (Join-Path $folder 'c0ffee00-0000-0000-0000-000000000000') | Out-Null
$lines = ($scenarioData.lines.PSObject.Properties | ForEach-Object { "`"$($_.Name)`": $($_.Value)" }) -join ', '
$file = (Join-Path $Root 'Generic\Text.cs').Replace('\', '\\')
Set-Content -Path (Join-Path $folder 'c0ffee00-0000-0000-0000-000000000000/coverage.json') -Value "{ `"Generic.dll`": { `"$file`": { `"Generic.Text`": { `"M`": { `"Lines`": { $lines }, `"Branches`": [] } } } } }"
}
$results = @($scenarioData.results | ForEach-Object { "<UnitTestResult testName=`"$($_.name)`" outcome=`"$($_.outcome)`" />" })
Set-Content -Path $ResultsFile -Value ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' + ($results -join '') + '</Results></TestRun>')
'@

    # A run of the scenario: the coverlet hits of Generic/Text.cs lines 1 and 2, and the cadence test's outcome.
    function New-Run([int] $Line1 = 1, [int] $Line2 = 0, [string] $Cadence = 'Passed', [object[]] $Others = @()) {
        $cadenceResult = if ($Cadence) { @(@{ name = $script:Cadence; outcome = $Cadence }) } else { @() }
        @{ lines = @{ '1' = $Line1; '2' = $Line2 }; results = @(@($cadenceResult) + @($Others)) }
    }

    function Invoke-Stability([object[]] $Runs) {
        $scenarioFile = Join-Path $TestDrive "scenario-$([guid]::NewGuid().ToString('N')).json"
        @{ runs = $Runs } | ConvertTo-Json -Depth 6 | Set-Content -Path $scenarioFile
        $wrapper = Join-Path $TestDrive "wrapper-$([guid]::NewGuid().ToString('N')).ps1"
        Set-Content -Path $wrapper -Value @"
`$env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = 'True'
& '$script:Script' -Runs $($Runs.Count) -RepoRoot '$script:Repo' -ResultsDir '$script:Results' -TestProjects 'A/ATests.csproj', 'B/BTests.csproj' ``
    -BuildCommand { param(`$c) Add-Content -Path '$script:Log' -Value "build `$c" } ``
    -TestRunCommand { param(`$p, `$c, `$f, `$r, `$cov) & '$script:FakeRun' `$p `$c `$f `$r `$cov '$scenarioFile' '$script:Log' '$script:Repo' }
exit `$LASTEXITCODE
"@
        $ErrorActionPreference = 'Continue'
        $output = '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper 2>&1 | ForEach-Object { "$_" } | Out-String
        [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    }

    function Get-Steps { @(Get-Content $script:Log) }
}

Describe 'coverage-stability.ps1' {
    BeforeEach {
        $script:Repo = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        $script:Results = Join-Path $TestDrive "results-$([guid]::NewGuid().ToString('N'))"
        $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
        New-Item -ItemType File -Force -Path (Join-Path $script:Repo 'Generic/Text.cs') | Out-Null
        git -C $script:Repo init -q
        git -C $script:Repo add Generic/Text.cs
    }

    It 'GivenACleanSeries_WhenRun_ThenExitsZeroSayingItIsStable' {
        # When
        $result = Invoke-Stability @((New-Run), (New-Run), (New-Run))

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Flipping lines: 0'
        $result.Output | Should -Match 'Cadence test passed in 3 of 3 runs'
        $result.Output | Should -Match 'Stable: no flipping line and 3 green cadence runs'
    }

    It 'GivenALineCoveredInSomeRunsOnly_WhenRun_ThenListsItAndFails' {
        # When: line 2 is covered in the second run only
        $result = Invoke-Stability @((New-Run), (New-Run -Line2 1), (New-Run))

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Flipping lines: 1'
        $result.Output | Should -Match 'Generic/Text\.cs:2 covered in 1 of 3 measured runs'
        $result.Output | Should -Not -Match 'Text\.cs:1 '
        $result.Output | Should -Match 'Not stable'
    }

    It 'GivenAFailedCadenceRun_WhenRun_ThenCountsItAndFails' {
        # When
        $result = Invoke-Stability @((New-Run), (New-Run -Cadence 'Failed'))

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Cadence test passed in 1 of 2 runs'
    }

    It 'GivenTheCadenceTestDidNotRunInARun_WhenRun_ThenThatRunIsNotGreen' {
        # When: as after the test is renamed or quarantined
        $result = Invoke-Stability @((New-Run), (New-Run -Cadence ''))

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Cadence test passed in 1 of 2 runs'
    }

    It 'GivenARunLeftNoCoverageReport_WhenRun_ThenListsItFinishesTheSeriesAndFails' {
        # Given: a crashed test host leaves no coverlet report in the second of three runs
        $broken = New-Run -Line2 1
        $broken.noCoverage = $true

        # When
        $result = Invoke-Stability @((New-Run), $broken, (New-Run))

        # Then: the other runs still count, and the run without a report is not taken as a flip
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'run 2: no coverage report from A/ATests\.csproj'
        $result.Output | Should -Match 'Flipping lines: 0'
        $result.Output | Should -Match 'Cadence test passed in 3 of 3 runs'
        $result.Output | Should -Match 'Not stable'
    }

    It 'GivenAnotherTestFails_WhenRun_ThenListsItAndFails' {
        # When
        $result = Invoke-Stability @((New-Run), (New-Run -Others @(@{ name = 'T.Unit.Flaky'; outcome = 'Failed' })))

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'run 2: Failed T\.Unit\.Flaky'
    }

    It 'GivenRuns_WhenRun_ThenBuildsOnceAndRunsEveryProjectsHardwareFreeTestsWithCoverageWithoutTheRobot' {
        # When: the environment says the robot may move
        Invoke-Stability @((New-Run), (New-Run)) | Out-Null

        # Then: the tier filter keeps physical and manual tests out, and the flag is forced to False as a fallback
        Get-Steps | Should -Be @(
            'build Release'
            'run 0 A/ATests.csproj filter=Quarantine!=true&Tier!=Physical&Tier!=Manual coverage=True robot=False'
            'run 0 B/BTests.csproj filter=Quarantine!=true&Tier!=Physical&Tier!=Manual coverage=True robot=False'
            'run 1 A/ATests.csproj filter=Quarantine!=true&Tier!=Physical&Tier!=Manual coverage=True robot=False'
            'run 1 B/BTests.csproj filter=Quarantine!=true&Tier!=Physical&Tier!=Manual coverage=True robot=False'
        )
    }

    It 'GivenFailingBuild_WhenRun_ThenFailsWithoutRunningTests' {
        # When
        $wrapper = Join-Path $TestDrive "wrapper-$([guid]::NewGuid().ToString('N')).ps1"
        Set-Content -Path $wrapper -Value "& '$script:Script' -Runs 2 -RepoRoot '$script:Repo' -ResultsDir '$script:Results' -TestProjects 'A/ATests.csproj' -BuildCommand { cmd /c exit 3 } -TestRunCommand { Add-Content -Path '$script:Log' -Value 'run' }; exit `$LASTEXITCODE"
        $ErrorActionPreference = 'Continue'
        '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper 2>&1 | Out-Null

        # Then
        $LASTEXITCODE | Should -Be 3
        $script:Log | Should -Not -Exist
    }

    It 'GivenDefaultTestRunCommand_WhenInspected_ThenCollectsCoverageThroughTheOneRunsettings' {
        # Given
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Script, [ref]$null, [ref]$null)
        $parameter = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'TestRunCommand' }

        # When / Then
        $parameter.DefaultValue.Extent.Text | Should -Match "'--settings', 'coverage\.runsettings', '--collect', 'XPlat Code Coverage'"
    }
}
