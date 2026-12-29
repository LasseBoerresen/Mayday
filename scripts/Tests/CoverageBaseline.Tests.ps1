#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for Invoke-CoverageCheck in scripts/coverage.ps1, the coverage ratchet against the merge-base: how it
# measures, caches and gives up on the merge-base's coverage.
#
# Each test checks a copy of a scratch git repository built once, with the merge-base's build and test runs replaced
# by fakes (CoverageCheckSupport.ps1). Names follow the repo's Given/When/Then convention.

Describe 'Invoke-CoverageCheck' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'CoverageCheckSupport.ps1')
    }

    BeforeEach {
        Reset-Base
        $script:Root = Copy-Fixture $script:RatchetRepo (Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))")
    }

    AfterAll { Remove-Variable -Name Base -Scope Global -ErrorAction SilentlyContinue }

    It 'GivenACacheMiss_WhenChecked_ThenMeasuresTheMergeBaseWithoutTheRobotInATemporaryWorktreeAndCachesIt' {
        # When
        $result = Invoke-Check $script:Root $script:Same

        # Then: built and tested once, with the gate's hardware-free filter and the branch's runsettings
        $result.ExitCode | Should -Be 0
        $global:Base.Log | Should -Be @('build Release', "test $script:TestProject Quarantine!=true&Tier!=Physical&Tier!=Manual settings=coverage.runsettings")
        $result.Output | Should -Match 'Measuring the merge-base'
        $result.Output | Should -Match 'Baseline: merge-base [0-9a-f]{40}, key [0-9a-f]{16}, measured'
        Get-CacheEntries $script:Root | Should -HaveCount 1
        Get-Worktrees $script:Root | Should -HaveCount 1
    }

    It 'GivenACachedBaseline_WhenCheckedAgain_ThenReusesItWithoutAWorktree' {
        # Given
        Invoke-Check $script:Root $script:Same | Out-Null
        $global:Base.Log.Clear()

        # When
        $result = Invoke-Check $script:Root $script:Dropped

        # Then: the cached baseline still finds the dropped line
        $global:Base.Log | Should -BeNullOrEmpty
        $result.Output | Should -Match ', cached'
        $result.Output | Should -Match 'Generic/Text.cs:4  dropped line: covered at the merge-base by: Hardware-free tests in GenericTests/GenericTests.csproj'
    }

    It 'GivenAKeyPartChanges_WhenChecked_ThenMeasuresTheBaselineAgain' {
        # Given
        Invoke-Check $script:Root $script:Same | Out-Null
        $global:Base.Log.Clear()

        # When: a new .NET SDK
        $result = Invoke-Check $script:Root $script:Same -Sdk '11.0.200'

        # Then
        $global:Base.Log | Should -Contain 'build Release'
        $result.Output | Should -Match ', measured'
        Get-CacheEntries $script:Root | Should -HaveCount 2
    }

    It 'GivenFiveOlderCachedBaselines_WhenANewOneIsMeasured_ThenDeletesTheOldestAndKeepsFive' {
        # Given: five entries of other keys, the oldest written 5 days ago
        $cache = Join-Path $script:Root '.git/coverage-baseline'
        New-Item -ItemType Directory -Force -Path $cache | Out-Null
        foreach ($age in 1..5) {
            $entry = Join-Path $cache "old$age.json"
            Set-Content -Path $entry -Value '{}'
            (Get-Item $entry).LastWriteTime = (Get-Date).AddDays(-$age)
        }

        # When
        $result = Invoke-Check $script:Root $script:Same

        # Then
        $result.Output | Should -Match ', measured'
        Get-CacheEntries $script:Root | Should -HaveCount 5
        Join-Path $cache 'old5.json' | Should -Not -Exist
    }

    It 'GivenAMergeBaseTestFailsOnceThenPasses_WhenChecked_ThenTheSecondRunIsUsed' {
        # Given
        $global:Base.Outcomes.Enqueue('Failed')

        # When
        $result = Invoke-Check $script:Root $script:Dropped

        # Then
        @($global:Base.Log | Where-Object { $_ -like 'test *' }) | Should -HaveCount 2
        $result.Output | Should -Match 'T\.Unit\.Flaky failed at the merge-base; running GenericTests/GenericTests.csproj once more'
        $result.Output | Should -Match 'Dropped lines: 1'
        Get-CacheEntries $script:Root | Should -HaveCount 1
    }

    It 'GivenAMergeBaseTestFailsTwiceInEnforceMode_WhenChecked_ThenWarnsBaselineUnavailablePassesCachesNothingAndRemovesTheWorktree' {
        # Given: line 4 lost its test, which no drop would report
        $global:Base.Outcomes.Enqueue('Failed'); $global:Base.Outcomes.Enqueue('Failed')
        # A temporary folder of this test's own, so a worktree that other test files create at the same time is not
        # taken for one this check left behind.
        $temp = Join-Path $TestDrive "temp-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $temp | Out-Null
        $oldTmp = $env:TMP

        # When
        try {
            $env:TMP = $temp
            $result = Invoke-Check $script:Root $script:Dropped -Mode Enforce
        }
        finally { $env:TMP = $oldTmp }

        # Then: degrade, never block (owner decision): the fix for the merge-base is pushed against that merge-base
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'WARNING: baseline unavailable: T\.Unit\.Flaky fails twice at the merge-base [0-9a-f]{40}; no drop and coverability not checked'
        $result.Output | Should -Match 'Dropped lines: 0'
        Get-CacheEntries $script:Root | Should -HaveCount 0
        Get-Worktrees $script:Root | Should -HaveCount 1
        $result.Output | Should -Match "build and hardware-free tests in $([regex]::Escape($temp))\\mayday-coverage-baseline-"
        @(Get-ChildItem -Path $temp -Filter 'mayday-coverage-baseline-*' -Directory) | Should -HaveCount 0
    }

    It 'GivenAMergeBaseTestFailsTwiceInReportMode_WhenChecked_ThenPassesSayingBaselineUnavailableAndSkipsNoDrop' {
        # Given
        $global:Base.Outcomes.Enqueue('Failed'); $global:Base.Outcomes.Enqueue('Failed')

        # When: line 4 lost its test, which no drop would report
        $result = Invoke-Check $script:Root $script:Dropped

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'report only'
        $result.Output | Should -Match 'WARNING: baseline unavailable'
        $result.Output | Should -Match 'Dropped lines: 0'
        Get-CacheEntries $script:Root | Should -HaveCount 0
    }

    It 'GivenTheMergeBaseDoesNotBuildInReportMode_WhenChecked_ThenPassesSayingBaselineUnavailable' {
        # Given
        $global:Base.BuildExit = 1

        # When
        $result = Invoke-Check $script:Root $script:Same

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'WARNING: baseline unavailable: the merge-base [0-9a-f]{40} does not build'
        Get-CacheEntries $script:Root | Should -HaveCount 0
        Get-Worktrees $script:Root | Should -HaveCount 1
    }

    It 'GivenTheMergeBaseDoesNotBuildInEnforceMode_WhenANewLineIsUncovered_ThenStillFailsOnDiffCoverage' {
        # Given
        $global:Base.BuildExit = 1
        Add-Content -Path (Join-Path $script:Root 'Generic/Text.cs') -Value '    int Line9 = 9;'

        # When
        $result = Invoke-Check $script:Root @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0; 9 = 0 } } -Mode Enforce

        # Then: only no drop and coverability are skipped
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'WARNING: baseline unavailable'
        $result.Output | Should -Match 'Generic/Text.cs:9  uncovered changed line'
    }

    It 'GivenNoMergeBase_WhenChecked_ThenThrowsFetchOriginFirst' {
        # Given
        Invoke-Git $script:Root update-ref -d refs/remotes/origin/master

        # When / Then
        { Invoke-Check $script:Root $script:Same } | Should -Throw '*fetch origin first*'
    }
}
