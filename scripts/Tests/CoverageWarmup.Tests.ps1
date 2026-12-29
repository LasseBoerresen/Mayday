#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/coverage-warmup.ps1 (MAY-170).
#
# The script is dot-sourced for its functions, in one scratch repository shared by every test; each test gets a cache
# folder of its own. The merge-base's build and test runs are replaced with fakes that log what ran and write the
# reports coverlet and the TRX logger would. Names follow the repo's Given/When/Then convention.

BeforeAll {
    $script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:Warmup = Join-Path $script:RepoRoot 'scripts\coverage-warmup.ps1'
    . $script:Warmup
    $script:TestProject = 'GenericTests/GenericTests.csproj'

    function Invoke-Git([string] $Root) {
        $ErrorActionPreference = 'Continue'
        git -C $Root -c user.name=t -c user.email=t@t @args 2>&1 | Out-Null
    }

    # A coverlet JSON report of Generic.dll for Generic/Text.cs under Root, lines 3 to 5 hit and line 6 not.
    function New-CoverletJson([string] $Root) {
        $hits = [ordered]@{ '3' = 1; '4' = 1; '5' = 1; '6' = 0 }
        @{ 'Generic.dll' = @{ "$($Root.TrimEnd('\'))\Generic\Text.cs" = @{ 'Generic.Text' = @{ 'M' = @{ Lines = $hits; Branches = @() } } } } } |
            ConvertTo-Json -Depth 8
    }

    # A repository whose origin/master is one commit: Generic/Text.cs, its test project and the coverage tooling the
    # baseline key hashes. Its own coverlet resolves 6.0.4, as the fake build does.
    $script:Root = Join-Path $TestDrive 'repo'
    foreach ($dir in 'Generic', 'GenericTests/obj', 'scripts', 'quality-gates') { New-Item -ItemType Directory -Force -Path (Join-Path $script:Root $dir) | Out-Null }
    Copy-Item (Join-Path $script:RepoRoot 'coverage.runsettings') $script:Root
    Copy-Item (Join-Path $script:RepoRoot 'scripts/coverage.ps1') (Join-Path $script:Root 'scripts')
    Copy-Item (Join-Path $script:RepoRoot 'quality-gates/coverage-ratchet.ps1') (Join-Path $script:Root 'quality-gates')
    Set-Content -Path (Join-Path $script:Root '.gitignore') -Value 'obj/', 'bin/'
    Set-Content -Path (Join-Path $script:Root 'Generic/Generic.csproj') -Value '<Project Sdk="Microsoft.NET.Sdk" />'
    Set-Content -Path (Join-Path $script:Root 'Generic/Text.cs') -Value (1..8 | ForEach-Object { "    int Line$_ = $_;" })
    Set-Content -Path (Join-Path $script:Root $script:TestProject) -Value '<Project Sdk="Microsoft.NET.Sdk" />'
    Set-Content -Path (Join-Path $script:Root 'Mayday.sln') -Value @'
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Generic", "Generic\Generic.csproj", "{5BA9A8F3-756D-4275-ACA5-70315632AA65}"
EndProject
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "GenericTests", "GenericTests\GenericTests.csproj", "{41CB9BD3-280C-4B96-9517-0BC8EC123E91}"
EndProject
'@
    Set-Content -Path (Join-Path $script:Root 'GenericTests/obj/project.assets.json') -Value '{ "libraries": { "coverlet.collector/6.0.4": {} } }'
    Invoke-Git $script:Root init -q
    Invoke-Git $script:Root config core.autocrlf false
    Invoke-Git $script:Root add -A
    Invoke-Git $script:Root commit -q -m base
    Invoke-Git $script:Root update-ref refs/remotes/origin/master HEAD
    $script:Commit = Resolve-CoverageWarmupCommit $script:Root 'origin/master'

    $script:Sdk = { '11.0.100' }
    $script:Build = {
        param($Root, $Configuration)
        $global:WarmupLog.Add("build $Configuration")
        New-Item -ItemType Directory -Force -Path (Join-Path $Root 'GenericTests/obj') | Out-Null
        Set-Content -Path (Join-Path $Root 'GenericTests/obj/project.assets.json') -Value '{ "libraries": { "coverlet.collector/6.0.4": {} } }'
        $global:LASTEXITCODE = $global:WarmupBuildExit
    }
    $script:TestRun = {
        param($Root, $Project, $Configuration, $Filter, $ResultsFile, $Settings)
        $global:WarmupLog.Add("test $Project $Configuration $Filter")
        New-Item -ItemType Directory -Force -Path (Split-Path $ResultsFile) | Out-Null
        Set-Content -Path $ResultsFile -Value ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' +
            '<UnitTestResult testName="T.Unit.Test" outcome="Passed" /></Results></TestRun>')
        $dir = Join-Path (Split-Path $ResultsFile) ([guid]::NewGuid().ToString())
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        Set-Content -Path (Join-Path $dir 'coverage.json') -Value (New-CoverletJson $Root)
        $global:LASTEXITCODE = 0
    }

    function New-Target {
        Get-CoverageWarmupTarget -RepoRoot $script:Root -Commit $script:Commit -Configuration 'Release' `
            -CacheDir (Join-Path $TestDrive "cache-$([guid]::NewGuid().ToString('N'))") -TestProjects @($script:TestProject) `
            -SdkVersionCommand $script:Sdk
    }

    function Invoke-Measurement($Target) {
        Invoke-CoverageWarmupMeasurement -Target $Target -RepoRoot $script:Root -BuildCommand $script:Build -TestRunCommand $script:TestRun 6>$null
    }
}

Describe 'coverage-warmup.ps1' {
    BeforeEach {
        $global:WarmupLog = New-Object System.Collections.Generic.List[string]
        $global:WarmupBuildExit = 0
        $script:Target = New-Target
        $script:Started = New-Object System.Collections.Generic.List[object]
        $script:Start = { param($Target) $script:Started.Add($Target) }
    }

    AfterAll {
        Remove-Variable -Name WarmupLog, WarmupBuildExit -Scope Global -ErrorAction SilentlyContinue
        # git writes its objects read-only, which Pester's own removal of the test drive cannot delete.
        Remove-Item -Recurse -Force -LiteralPath $script:Root -ErrorAction SilentlyContinue
    }

    Describe 'Resolve-CoverageWarmupCommit' {
        It 'GivenARepositoryWithoutTheUpstream_WhenResolved_ThenReturnsNothing' {
            Resolve-CoverageWarmupCommit $script:Root 'origin/no-such-branch' | Should -BeNullOrEmpty
        }

        It 'GivenTheUpstream_WhenResolved_ThenReturnsTheCommitItPointsAt' {
            $script:Commit | Should -Match '^[0-9a-f]{40}$'
        }
    }

    Describe 'Start-CoverageWarmup' {
        BeforeEach { Mock Get-RobotAdapterPort { 'COM11' } }

        It 'GivenNoCachedBaselineAndNoMeasurementRunning_WhenTriggered_ThenStartsOneMeasurementOfTheCommit' {
            # When
            $status = Start-CoverageWarmup $script:Target $script:Start

            # Then
            $status | Should -Be 'started'
            $script:Started | Should -HaveCount 1
            $script:Started[0].Commit | Should -Be $script:Commit
        }

        It 'GivenACachedBaseline_WhenTriggered_ThenStartsNothing' {
            # Given
            Invoke-Measurement $script:Target | Out-Null

            # When
            $status = Start-CoverageWarmup $script:Target $script:Start

            # Then
            $status | Should -Be 'cached'
            $script:Started | Should -HaveCount 0
        }

        It 'GivenACommitThatCouldNotBeMeasured_WhenTriggeredAgain_ThenStartsNothingAndSaysWhy' {
            # Given: the commit does not build, which measuring it again would not change
            $global:WarmupBuildExit = 1
            Invoke-Measurement $script:Target | Out-Null

            # When
            $status = Start-CoverageWarmup $script:Target $script:Start

            # Then
            $status | Should -Match '^unavailable: the merge-base [0-9a-f]{40} does not build'
            $script:Started | Should -HaveCount 0
        }

        It 'GivenTheRobotIsNotConnected_WhenTriggered_ThenStartsNothingAndSaysSo' {
            # Given
            Mock Get-RobotAdapterPort { }

            # When
            $status = Start-CoverageWarmup $script:Target $script:Start

            # Then
            $status | Should -Be 'robot not connected'
            $script:Started | Should -HaveCount 0
        }

        It 'GivenAMeasurementRunningForTheCommit_WhenTriggeredAgain_ThenStartsNoSecond' {
            # Given: a measurement holds the lock
            $lock = Open-CoverageBaselineLock $script:Target.LockFile
            try {
                # When
                $status = Start-CoverageWarmup $script:Target $script:Start
            }
            finally { $lock.Dispose() }

            # Then
            $status | Should -Be 'running'
            $script:Started | Should -HaveCount 0
        }
    }

    Describe 'Invoke-CoverageWarmupMeasurement' {
        It 'GivenNoCachedBaseline_WhenMeasured_ThenBuildsAndRunsTheHardwareFreeTestsInReleaseAndCachesTheEntryAPushReads' {
            # When
            $status = Invoke-Measurement $script:Target

            # Then
            $status | Should -Be 'measured'
            $global:WarmupLog | Should -Be @('build Release', "test $script:TestProject Release Quarantine!=true&Tier!=Physical&Tier!=Manual")
            $script:Target.CacheFile | Should -Exist
            $script:Target.ResultsDir | Should -Not -Exist
        }

        It 'GivenAMeasurementHoldsTheLock_WhenMeasuredAgain_ThenBuildsNothing' {
            # Given
            $lock = Open-CoverageBaselineLock $script:Target.LockFile
            try {
                # When
                $status = Invoke-Measurement $script:Target
            }
            finally { $lock.Dispose() }

            # Then
            $status | Should -Be 'running'
            $global:WarmupLog | Should -BeNullOrEmpty
            $script:Target.CacheFile | Should -Not -Exist
        }

        It 'GivenTheLockFileOfACrashedMeasurement_WhenMeasured_ThenMeasuresAndReleasesTheLock' {
            # Given: the file is left, but no process holds it
            New-Item -ItemType Directory -Force -Path $script:Target.CacheDir | Out-Null
            Set-Content -Path $script:Target.LockFile -Value 'left by a crashed run'

            # When
            $status = Invoke-Measurement $script:Target

            # Then
            $status | Should -Be 'measured'
            $lock = Open-CoverageBaselineLock $script:Target.LockFile
            $lock | Should -Not -BeNullOrEmpty
            $lock.Dispose()
        }

        It 'GivenTheCommitDoesNotBuild_WhenMeasured_ThenReportsItUnavailableAndCachesNothing' {
            # Given
            $global:WarmupBuildExit = 1

            # When
            $status = Invoke-Measurement $script:Target

            # Then
            $status | Should -Match '^unavailable: the merge-base [0-9a-f]{40} does not build'
            $script:Target.CacheFile | Should -Not -Exist
        }
    }

    Describe 'A push after the warm-up' {
        BeforeAll {
            # The pre-push gate's coverage step, in Release, on a branch whose merge-base is origin/master and that
            # changes nothing. Returns its output.
            function Invoke-PushCheck([string] $CacheDir, [hashtable] $Extra = @{}) {
                $results = Join-Path $TestDrive "results-$([guid]::NewGuid().ToString('N'))"
                $folder = Join-Path $results 'run-0'
                New-Item -ItemType Directory -Force -Path (Join-Path $folder 'report') | Out-Null
                Set-Content -Path (Join-Path $folder 'report/coverage.json') -Value (New-CoverletJson $script:Root)
                $runs = @([pscustomobject]@{ Name = "Hardware-free tests in $script:TestProject"; Project = $script:TestProject; Physical = $false; Quarantined = $false; Folder = $folder })
                @(Invoke-CoverageCheck -RepoRoot $script:Root -ResultsDir $results -Runs $runs -Mode Enforce -Configuration Release `
                    -CacheDir $CacheDir -SdkVersionCommand $script:Sdk -BaselineBuildCommand $script:Build `
                    -BaselineTestRunCommand $script:TestRun @Extra 6>&1 | ForEach-Object { "$_" }) -join "`n"
            }
        }

        It 'GivenTheWarmedBaselineOfItsMergeBase_WhenThePushChecksCoverage_ThenReadsItAsCachedWithoutBuildingOrTesting' {
            # Given: the warm-up measured origin/master
            Invoke-Measurement $script:Target | Out-Null
            $global:WarmupLog.Clear()

            # When
            $output = Invoke-PushCheck $script:Target.CacheDir

            # Then
            $global:LASTEXITCODE | Should -Be 0
            $output | Should -Match "Baseline: merge-base $script:Commit, key $($script:Target.Key.Hash), cached"
            $global:WarmupLog | Should -BeNullOrEmpty
        }

        It 'GivenAWarmUpMeasuringItsMergeBase_WhenThePushChecksCoverage_ThenWaitsForItAndReadsItsEntryWithoutBuilding' {
            # Given: another process holds the lock, then writes the entry and releases it 2 s later
            $measured = New-Target
            Invoke-Measurement $measured | Out-Null
            $global:WarmupLog.Clear()
            $ready = Join-Path $TestDrive "ready-$([guid]::NewGuid().ToString('N'))"
            $warmup = Start-Job -ArgumentList $script:Target.LockFile, $measured.CacheFile, $script:Target.CacheFile, $ready {
                param($LockFile, $Source, $CacheFile, $Ready)
                New-Item -ItemType Directory -Force -Path (Split-Path $LockFile) | Out-Null
                $lock = [IO.File]::Open($LockFile, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
                Set-Content -Path $Ready -Value 'held'
                Start-Sleep -Seconds 2
                Copy-Item -LiteralPath $Source -Destination $CacheFile
                $lock.Dispose()
            }
            try {
                $clock = [Diagnostics.Stopwatch]::StartNew()
                while (-not (Test-Path -LiteralPath $ready) -and $clock.Elapsed.TotalSeconds -lt 60) { Start-Sleep -Milliseconds 100 }
                $ready | Should -Exist

                # When
                $output = Invoke-PushCheck $script:Target.CacheDir
            }
            finally { $warmup | Wait-Job -Timeout 60 | Remove-Job -Force }

            # Then
            $global:LASTEXITCODE | Should -Be 0
            $output | Should -Match 'waiting up to 15 min'
            $output | Should -Match "Baseline: merge-base $script:Commit, key $($script:Target.Key.Hash), cached"
            $global:WarmupLog | Should -BeNullOrEmpty
        }

        It 'GivenAWarmUpStillMeasuringAtTheTimeout_WhenThePushChecksCoverage_ThenMeasuresTheMergeBaseItself' {
            # Given
            $lock = Open-CoverageBaselineLock $script:Target.LockFile
            try {
                # When
                $output = Invoke-PushCheck $script:Target.CacheDir @{ BaselineWaitTimeout = [TimeSpan]::FromSeconds(1) }
            }
            finally { $lock.Dispose() }

            # Then
            $output | Should -Match 'timed out'
            $output | Should -Match ', measured'
            $global:WarmupLog | Should -Contain 'build Release'
        }

        It 'GivenTheLockFileOfACrashedWarmUp_WhenThePushChecksCoverage_ThenMeasuresWithoutWaiting' {
            # Given: the file is left, but no process holds it
            New-Item -ItemType Directory -Force -Path $script:Target.CacheDir | Out-Null
            Set-Content -Path $script:Target.LockFile -Value 'left by a crashed run'

            # When
            $output = Invoke-PushCheck $script:Target.CacheDir

            # Then
            $output | Should -Not -Match 'waiting'
            $output | Should -Match ', measured'
        }
    }

    Describe 'The script' {
        It 'GivenNoUpstream_WhenTriggered_ThenExitsZeroWithNothingToWarm' {
            # Given: a repository without origin/master
            $root = Join-Path $TestDrive 'no-upstream'
            New-Item -ItemType Directory -Force -Path $root | Out-Null
            Invoke-Git $root init -q

            # When
            $ErrorActionPreference = 'Continue'
            $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $script:Warmup -RepoRoot $root 2>&1 | ForEach-Object { "$_" } | Out-String

            # Then
            $LASTEXITCODE | Should -Be 0
            $output | Should -Match 'No origin/master; nothing to warm.'
        }

        It 'GivenTheClaudeCodeSettings_WhenRead_ThenAStopHookTriggersTheWarmUp' {
            $settings = Get-Content -Raw -Path (Join-Path $script:RepoRoot '.claude/settings.json') | ConvertFrom-Json
            $commands = @($settings.hooks.Stop | ForEach-Object { $_.hooks } | ForEach-Object { $_.command })
            @($commands | Where-Object { $_ -match 'scripts/coverage-warmup\.ps1"?$' }) | Should -HaveCount 1
        }
    }
}
