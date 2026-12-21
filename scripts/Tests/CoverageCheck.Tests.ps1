#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for Invoke-CoverageCheck in scripts/coverage.ps1, the coverage ratchet against the merge-base: which lines
# it fails or reports, and how it treats a change of the coverlet version.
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

    It 'GivenALineLostItsTestInEnforceMode_WhenChecked_ThenFailsListingItTheMergeBaseAndTheReport' {
        # When
        $result = Invoke-Check $script:Root $script:Dropped -Mode Enforce

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'enforcing'
        $result.Output | Should -Match 'Generic/Text.cs:4  dropped line'
        $result.Output | Should -Match 'Full report: .*report\.txt'
        $result.Report | Should -Match 'DroppedLine Generic/Text.cs:4'
    }

    It 'GivenALineLostItsTestInReportMode_WhenChecked_ThenPrintsItMarkedReportOnlyAndPasses' {
        # When
        $result = Invoke-Check $script:Root $script:Dropped

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'report only: violations do not fail this run'
        $result.Output | Should -Match 'Generic/Text.cs:4  dropped line'
    }

    It 'GivenANewUncoveredLineInEnforceMode_WhenChecked_ThenFailsNamingIt' {
        # Given: a new line 9, uncovered
        Add-Content -Path (Join-Path $script:Root 'Generic/Text.cs') -Value '    int Line9 = 9;'
        $lines = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0; 9 = 0 } }

        # When
        $result = Invoke-Check $script:Root $lines -Mode Enforce

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'Generic/Text.cs:9  uncovered changed line'
    }

    It 'GivenCoveredChangesAndNoDropInEnforceMode_WhenChecked_ThenPasses' {
        # Given: a new line 9, covered
        Add-Content -Path (Join-Path $script:Root 'Generic/Text.cs') -Value '    int Line9 = 9;'
        $lines = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0; 9 = 1 } }

        # When
        $result = Invoke-Check $script:Root $lines -Mode Enforce

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Uncovered changed lines: 0'
    }

    It 'GivenAnExemptFileAndAnExemptionAddedSinceTheMergeBase_WhenChecked_ThenItsLinesPassAndTheEntryIsPrinted' {
        # Given
        Set-Content -Path (Join-Path $script:Root 'coverage-exemptions.txt') -Value '# Program logic the gate cannot run.', 'Generic/Text.cs'

        # When
        $result = Invoke-Check $script:Root $script:Dropped -Mode Enforce

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Notice: Exemption added since the merge-base: Generic/Text.cs'
    }

    It 'GivenACachedBaseline_WhenTheBranchResolvesAnotherCoverletVersion_ThenComparesWithTheVersionStoredInTheEntry' {
        # Given: the baseline was cached with 6.0.4; the branch now resolves 6.0.5 and changes a .cs file
        Invoke-Check $script:Root $script:Same | Out-Null
        $global:Base.Log.Clear()
        Set-CoverletVersion $script:Root '6.0.5'
        Add-Content -Path (Join-Path $script:Root 'Generic/Text.cs') -Value '    int Line9 = 9;'

        # When
        $result = Invoke-Check $script:Root @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0; 9 = 1 } } -Mode Enforce

        # Then
        $global:Base.Log | Should -BeNullOrEmpty
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'coverlet changed: GenericTests/GenericTests.csproj 6\.0\.4 -> 6\.0\.5; land the upgrade in a PR that changes nothing else'
    }

    It 'GivenAnotherCoverletVersionAndACompileRemove_WhenCheckedInEnforceMode_ThenFails' {
        # Given: the version line changes, and the test project also stops compiling a file
        Set-CoverletVersion $script:Root '6.0.5'
        $project = Join-Path $script:Root $script:TestProject
        (Get-Content $project) -replace '6\.0\.4', '6.0.5' -replace '  </ItemGroup>', "    <Compile Remove=`"Hidden.cs`" />`n  </ItemGroup>" | Set-Content $project

        # When
        $result = Invoke-Check $script:Root $script:Same -Mode Enforce

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'Coverlet changed: 1'
    }

    It 'GivenAnotherCoverletVersionAndACodeChange_WhenCheckedInReportMode_ThenPrintsTheViolationAndPasses' {
        # Given
        Set-CoverletVersion $script:Root '6.0.5'
        Add-Content -Path (Join-Path $script:Root 'Generic/Text.cs') -Value '    int Line9 = 9;'

        # When
        $result = Invoke-Check $script:Root @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0; 9 = 1 } }

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Coverlet changed: 1'
    }

    It 'GivenOnlyTheCoverletVersionLineChanges_WhenCheckedInEnforceMode_ThenPassesSkippingNoDropWithANotice' {
        # Given: an upgrade PR of its own; line 4 drops, which no drop would report
        Set-CoverletVersion $script:Root '6.0.5'
        $project = Join-Path $script:Root $script:TestProject
        (Get-Content $project) -replace '6\.0\.4', '6.0.5' | Set-Content $project

        # When
        $result = Invoke-Check $script:Root $script:Dropped -Mode Enforce

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Notice: coverlet changed \(GenericTests/GenericTests.csproj 6\.0\.4 -> 6\.0\.5\): no drop and coverability not checked'
        $result.Output | Should -Match 'Dropped lines: 0'
    }
}
