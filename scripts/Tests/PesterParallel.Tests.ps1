#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/pester-parallel.ps1.
#
# Each test writes small Pester files into a scratch folder and runs the runner on it, in this session
# (ScriptTestSupport.ps1), as the gate runs it. The runner starts real powershell processes. Names follow the repo's
# Given/When/Then convention.

BeforeAll {
    $script:Runner = Join-Path $PSScriptRoot '..\pester-parallel.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
    . (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')

    # Writes Files (name -> content) into a new folder and runs the runner on it from that folder.
    function Invoke-Runner([hashtable] $Files, [int] $Workers = 2, [hashtable] $Arguments = @{}) {
        $folder = Join-Path $TestDrive "tests-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $folder | Out-Null
        foreach ($name in $Files.Keys) { Set-Content -Path (Join-Path $folder $name) -Value $Files[$name] }
        Push-Location $folder
        $parameters = @{ Path = @('.'); Workers = $Workers }
        foreach ($name in $Arguments.Keys) { $parameters[$name] = $Arguments[$name] }
        try { Invoke-InSession $script:Runner $parameters }
        finally { Pop-Location }
    }
}

Describe 'pester-parallel.ps1' {
    It 'GivenPassingFiles_WhenRun_ThenExitsZeroCountingTheirTestsAndRunsThemHereWithAnEmptyInput' {
        # Given: one test checks the folder it runs in, one that standard input is empty, not waiting for a console
        $files = @{
            'Location.Tests.ps1' = "Describe 'Location' { It 'IsTheRunners' { (Get-Location).ProviderPath | Should -Be `$PSScriptRoot } }"
            'Input.Tests.ps1' = "Describe 'Input' { It 'IsEmpty' { [Console]::In.ReadToEnd() | Should -BeNullOrEmpty }; It 'Adds' { 1 + 1 | Should -Be 2 } }"
        }

        # When
        $result = Invoke-Runner $files

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match '-- Location\.Tests\.ps1 \('
        $result.Output | Should -Match '-- Input\.Tests\.ps1 \('
        $result.Output | Should -Match '== Pester: 2 files, 3 tests, 0 failed'
    }

    It 'GivenAFileAsThePath_WhenRun_ThenRunsOnlyThatFile' {
        # Given
        $files = @{
            'Asked.Tests.ps1' = "Describe 'Leg' { It 'Lifts' { 1 | Should -Be 1 } }"
            'Other.Tests.ps1' = "Describe 'Arm' { It 'Waves' { 1 | Should -Be 2 } }"
        }

        # When
        $result = Invoke-Runner $files -Arguments @{ Path = @('Asked.Tests.ps1') }

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match '-- Asked\.Tests\.ps1 \('
        $result.Output | Should -Match '== Pester: 1 files, 1 tests, 0 failed'
    }

    It 'GivenAFailingTestAFailingBlockAndABrokenFile_WhenRun_ThenExitsOneNamingEachWithItsFile' {
        # Given
        $files = @{
            'Test.Tests.ps1' = "Describe 'Leg' { It 'Lifts' { 1 | Should -Be 2 }; It 'Steps' { 1 | Should -Be 1 } }"
            'Block.Tests.ps1' = "Describe 'Arm' { BeforeAll { throw 'no arm' }; It 'Waves' { 1 | Should -Be 1 } }"
            'Broken.Tests.ps1' = "Describe 'Body' { It 'Stands' {"
            'Passing.Tests.ps1' = "Describe 'Head' { It 'Turns' { 1 | Should -Be 1 } }"
        }

        # When
        $result = Invoke-Runner $files

        # Then: every file still ran, and each failure is named with its file
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match '== Pester: 4 files, \d+ tests, \d+ failed'
        $result.Output | Should -Match 'FAILED Test\.Tests\.ps1: Leg\.Lifts'
        $result.Output | Should -Not -Match 'FAILED Test\.Tests\.ps1: Leg\.Steps'
        $result.Output | Should -Match 'FAILED Block\.Tests\.ps1: Arm \(a block that failed to run\)'
        $result.Output | Should -Match 'FAILED Broken\.Tests\.ps1: failed to run .*Broken\.Tests\.ps1'
        $result.Output | Should -Not -Match 'FAILED Passing\.Tests\.ps1'
    }

    It 'GivenTwoFilesThatEachWaitForTheOther_WhenRunWithTwoWorkers_ThenBothPass' {
        # Given: each file marks that it started and passes only once the other has started too, which needs both to
        # run at once
        $wait = {
            param($Mine, $Other)
            "Describe '$Mine' { It 'MeetsTheOther' {
                Set-Content -Path (Join-Path `$PSScriptRoot '$Mine.started') -Value 1
                `$deadline = (Get-Date).AddSeconds(30)
                while (-not (Test-Path (Join-Path `$PSScriptRoot '$Other.started')) -and (Get-Date) -lt `$deadline) { Start-Sleep -Milliseconds 50 }
                Join-Path `$PSScriptRoot '$Other.started' | Should -Exist
            } }"
        }
        $files = @{ 'First.Tests.ps1' = (& $wait 'First' 'Second'); 'Second.Tests.ps1' = (& $wait 'Second' 'First') }

        # When
        $result = Invoke-Runner $files -Workers 2

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match '== Pester: 2 files, 2 tests, 0 failed'
    }

    It 'GivenATestTimesPath_WhenRun_ThenWritesEveryTestsFileTimeAndOutcomeThere' {
        # Given
        $times = Join-Path $TestDrive 'new-folder/times.json'
        $files = @{
            'Leg.Tests.ps1' = "Describe 'Leg' { It 'Lifts' { Start-Sleep -Milliseconds 300 }; It 'Steps' { 1 | Should -Be 2 } }"
            'Arm.Tests.ps1' = "Describe 'Arm' { It 'Waves' { 1 | Should -Be 1 } }"
        }

        # When
        $null = Invoke-Runner $files -Arguments @{ TestTimesPath = $times }

        # Then
        $tests = @(Get-Content -LiteralPath $times -Raw | ConvertFrom-Json | ForEach-Object { $_ } | Sort-Object Test)
        $tests | ForEach-Object { "$($_.File) $($_.Test) $($_.Passed)" } |
            Should -Be 'Arm.Tests.ps1 Arm.Waves True', 'Leg.Tests.ps1 Leg.Lifts True', 'Leg.Tests.ps1 Leg.Steps False'
        $tests[1].Seconds | Should -BeGreaterOrEqual 0.3
    }

    It 'GivenAFileThatChangesItsConsolesInputEncoding_WhenRun_ThenThisConsoleKeepsItsOwn' {
        # Given: dotnet does the same to the console it runs in, for every process that shares it
        Add-Type -Namespace PesterParallelTests -Name Console -MemberDefinition @'
[DllImport("kernel32.dll")] public static extern uint GetConsoleCP();
[DllImport("kernel32.dll")] public static extern bool SetConsoleCP(uint codePage);
'@
        $before = [PesterParallelTests.Console]::GetConsoleCP()
        $other = if ($before -eq 65001) { 850 } else { 65001 }
        $files = @{
            'Encoding.Tests.ps1' = "Describe 'Encoding' { It 'Changes' { [Console]::InputEncoding = [Text.Encoding]::GetEncoding($other) } }"
        }

        # When
        try {
            $result = Invoke-Runner $files
            $after = [PesterParallelTests.Console]::GetConsoleCP()
        }
        finally { $null = [PesterParallelTests.Console]::SetConsoleCP($before) }

        # Then
        $result.ExitCode | Should -Be 0
        $before | Should -Not -Be 0 -Because 'without a console this test shows nothing'
        $after | Should -Be $before
    }

    It 'GivenNoTestFile_WhenRun_ThenExitsOneSayingSo' {
        # When
        $result = Invoke-Runner @{ 'Helper.ps1' = '1' }

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'No \*\.Tests\.ps1 file found'
    }
}
