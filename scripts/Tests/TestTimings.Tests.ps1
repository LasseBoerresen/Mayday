#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/test-timings.ps1: the gate's timing history and dashboard (MAY-163). Pure functions, in this
# session, on files in TestDrive.

BeforeAll {
    . (Join-Path $PSScriptRoot '..\test-timings.ps1')

    function New-Trx([string] $Path, [object[]] $Results) {
        $rows = foreach ($r in $Results) {
            "<UnitTestResult testName='$($r.Name)' duration='$($r.Duration)' outcome='$($r.Outcome)' />"
        }
        Set-Content -LiteralPath $Path -Value @"
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>$($rows -join '')</Results></TestRun>
"@
    }
}

Describe 'Get-GateName' {
    It 'GivenPhysical_WhenNamingTheGate_ThenItIsThePrePushGate' {
        Get-GateName $true | Should -Be 'pre-push gate'
    }

    It 'GivenNoPhysical_WhenNamingTheGate_ThenItIsTheTurnEndGate' {
        Get-GateName $false | Should -Be 'turn-end gate'
    }
}

Describe 'Read-TrxSlowTests' {
    It 'GivenATrxFile_WhenRead_ThenReturnsTestsOfAtLeast0.1sNamedByProjectWithTheirOutcome' {
        $path = Join-Path $TestDrive 'MaydayTests.trx'
        New-Trx $path @(
            @{ Name = 'Fast'; Duration = '00:00:00.0500000'; Outcome = 'Passed' }
            @{ Name = 'Slow'; Duration = '00:00:02.5000000'; Outcome = 'Passed' }
            @{ Name = 'SlowFail'; Duration = '00:00:00.1000000'; Outcome = 'Failed' }
        )

        $tests = @(Read-TrxSlowTests $path)

        $tests.Name | Should -Be @('MaydayTests/Slow', 'MaydayTests/SlowFail')
        $tests[0].Seconds | Should -Be 2.5
        $tests[0].Passed | Should -BeTrue
        $tests[1].Passed | Should -BeFalse
    }

    It 'GivenAPrePushRunFileNamedAfterItsProjectAndRun_WhenRead_ThenNamesTheTestByTheProjectOnly' {
        $path = Join-Path $TestDrive 'DynamixelTests-run-3.trx'
        New-Trx $path @(@{ Name = 'Moves'; Duration = '00:00:01'; Outcome = 'Passed' })

        (Read-TrxSlowTests $path).Name | Should -Be 'DynamixelTests/Moves'
    }
}

Describe 'Read-PesterSlowTests' {
    It 'GivenTheTimesOfAScriptTestRun_WhenRead_ThenReturnsTestsOfAtLeast0.1sNamedByFileAndPath' {
        $path = Join-Path $TestDrive 'pester-times.json'
        Set-Content -Path $path -Value '[
            { "File": "scripts/Tests/A.Tests.ps1", "Test": "A.fast", "Seconds": 0.05, "Passed": true },
            { "File": "scripts/Tests/A.Tests.ps1", "Test": "A.slow", "Seconds": 3, "Passed": false } ]'

        $tests = @(Read-PesterSlowTests $path)

        $tests.Name | Should -Be 'Pester/A.Tests.ps1/A.slow'
        $tests.Seconds | Should -Be 3
        $tests.Passed | Should -BeFalse
    }

    It 'GivenNoScriptTestRan_WhenRead_ThenReturnsNothing' {
        @(Read-PesterSlowTests (Join-Path $TestDrive 'missing.json')) | Should -HaveCount 0
    }
}

Describe 'Select-SlowestTests' {
    It 'Given40Tests_WhenSelectingTheSlowest5Percent_ThenReturnsThe2SlowestSlowestFirst' {
        $tests = 1..40 | ForEach-Object { [pscustomobject]@{ Name = "t$_"; Seconds = $_ } }

        (Select-SlowestTests $tests).Name | Should -Be @('t40', 't39')
    }

    It 'GivenOneTest_WhenSelectingTheSlowest5Percent_ThenReturnsIt' {
        (Select-SlowestTests @([pscustomobject]@{ Name = 'only'; Seconds = 1 })).Name | Should -Be 'only'
    }
}

Describe 'Add-TimingRecords and Read-TimingHistory' {
    BeforeEach { $script:Dir = Join-Path $TestDrive "timings-$([guid]::NewGuid().ToString('N'))" }

    It 'GivenTwoRuns_WhenAppendedAndRead_ThenEveryRecordKeepsItsRunGateAndConfiguration' {
        Add-TimingRecords -Dir $script:Dir -RunId 'r1' -Gate 'turn-end gate' -Configuration 'Debug' -Records @(
            [pscustomobject]@{ Kind = 'step'; Name = 'Build (Debug)'; Seconds = 12.3456; Passed = $true })
        Add-TimingRecords -Dir $script:Dir -RunId 'r2' -Gate 'pre-push gate' -Configuration 'Release' -Records @(
            [pscustomobject]@{ Kind = 'project'; Name = 'MaydayTests'; Seconds = 100; Passed = $false })

        $history = @(Read-TimingHistory $script:Dir)

        $history.Count | Should -Be 2
        $history[0].Run | Should -Be 'r1'
        $history[0].Gate | Should -Be 'turn-end gate'
        $history[0].Seconds | Should -Be 12.346
        $history[1].Configuration | Should -Be 'Release'
        $history[1].Passed | Should -BeFalse
    }

    It 'GivenALineCutShort_WhenRead_ThenStillReturnsTheOtherLines' {
        Add-TimingRecords -Dir $script:Dir -RunId 'r1' -Gate 'g' -Configuration 'Debug' -Records @(
            [pscustomobject]@{ Kind = 'step'; Name = 'a'; Seconds = 1; Passed = $true })
        Add-Content -LiteralPath (Join-Path $script:Dir 'history.jsonl') -Value '{"Run":"r2","Gat'

        @(Read-TimingHistory $script:Dir).Name | Should -Be 'a'
    }

    It 'GivenNoHistory_WhenRead_ThenReturnsNothing' {
        @(Read-TimingHistory $script:Dir).Count | Should -Be 0
    }

    It 'GivenAHistoryOverTheLineLimit_WhenARunIsAppended_ThenKeepsTheNewestHalf' {
        1..12 | ForEach-Object {
            Add-TimingRecords -Dir $script:Dir -RunId "r$_" -Gate 'g' -Configuration 'Debug' -MaxLines 10 -Records @(
                [pscustomobject]@{ Kind = 'step'; Name = 'a'; Seconds = $_; Passed = $true })
        }

        (@(Read-TimingHistory $script:Dir) | ForEach-Object Run) | Should -Be @('r7', 'r8', 'r9', 'r10', 'r11', 'r12')
    }
}

Describe 'Write-TimingDashboard' {
    BeforeEach { $script:Dir = Join-Path $TestDrive "timings-$([guid]::NewGuid().ToString('N'))" }

    It 'GivenRunsOfBothGates_WhenWritten_ThenChartsEachGateAndListsTheLatestRunsSlowestTests' {
        foreach ($run in 'r1', 'r2') {
            Add-TimingRecords -Dir $script:Dir -RunId $run -Gate 'turn-end gate' -Configuration 'Debug' -Records @(
                [pscustomobject]@{ Kind = 'step'; Name = 'Build (Debug)'; Seconds = 10; Passed = $true }
                [pscustomobject]@{ Kind = 'project'; Name = 'MaydayTests'; Seconds = 90; Passed = $true }
                [pscustomobject]@{ Kind = 'test'; Name = "MaydayTests/Slow<$run>"; Seconds = 5; Passed = $true })
        }
        Add-TimingRecords -Dir $script:Dir -RunId 'r3' -Gate 'pre-push gate' -Configuration 'Release' -Records @(
            [pscustomobject]@{ Kind = 'step'; Name = 'Tests with the robot'; Seconds = 300; Passed = $true })

        $path = Write-TimingDashboard -Dir $script:Dir
        $html = Get-Content -LiteralPath $path -Raw

        $path | Should -Be (Join-Path $script:Dir 'dashboard.html')
        $html | Should -Match '<h2>turn-end gate</h2>'
        $html | Should -Match '<h2>pre-push gate</h2>'
        $html | Should -Match 'Build \(Debug\), r2: 10 s'
        $html | Should -Match 'MaydayTests, r1: 90 s'
        $html | Should -Match 'MaydayTests/Slow&lt;r2&gt;'
        $html | Should -Not -Match 'MaydayTests/Slow&lt;r1&gt;'
    }

    It 'GivenNoHistory_WhenWritten_ThenSaysNoRunIsRecorded' {
        Get-Content -LiteralPath (Write-TimingDashboard -Dir $script:Dir) -Raw | Should -Match 'No gate run recorded yet'
    }
}
