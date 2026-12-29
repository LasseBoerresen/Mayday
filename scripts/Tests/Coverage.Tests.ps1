#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/coverage.ps1 and coverage.runsettings; the coverage ratchet's check (Invoke-CoverageCheck) is
# tested in CoverageBaseline.Tests.ps1 and CoverageCheck.Tests.ps1, so the parallel runner runs it beside these.
#
# coverage.ps1 is dot-sourced, as gate.ps1 does. The coverlet reports come from fixtures in fixtures/coverage, whose
# {{ROOT}} is replaced by a scratch git repository's root, the way coverlet writes the absolute paths of the worktree
# it ran in. Each scratch repository is built once and copied for every test (ScriptTestSupport.ps1). Names follow the
# repo's Given/When/Then convention.

BeforeAll {
    $script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:Fixtures = Join-Path $PSScriptRoot 'fixtures\coverage'
    . (Join-Path $PSScriptRoot '..\coverage.ps1')
    . (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')

    # A scratch repository with two production projects, one test project and an ignored obj folder. RobotDomain/New.cs
    # is untracked but not ignored: a new file the push has not committed yet.
    function New-ScratchRepo {
        $root = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        foreach ($file in 'Generic/Text.cs', 'Generic/obj/Release/net10.0/Generic.AssemblyInfo.g.cs', 'RobotDomain/Angle.cs',
            'RobotDomain/New.cs', 'Ellie/EllieMain/Program.cs') {
            New-Item -ItemType File -Force -Path (Join-Path $root $file) | Out-Null
        }
        Set-Content -Path (Join-Path $root '.gitignore') -Value 'obj/'
        Set-Content -Path (Join-Path $root 'Generic/Generic.csproj') -Value '<Project Sdk="Microsoft.NET.Sdk" />'
        Set-Content -Path (Join-Path $root 'RobotDomain/RobotDomain.csproj') -Value '<Project><PropertyGroup><AssemblyName>RobotDomain</AssemblyName></PropertyGroup></Project>'
        Set-Content -Path (Join-Path $root 'Ellie/EllieMain/EllieMain.csproj') -Value '<Project Sdk="Microsoft.NET.Sdk" />'
        Set-Content -Path (Join-Path $root 'Mayday.sln') -Value @'
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Generic", "Generic\Generic.csproj", "{5BA9A8F3-756D-4275-ACA5-70315632AA65}"
EndProject
Project("{2150E333-8FDC-42A3-9474-1A3956D46DE8}") = "Ellie", "Ellie", "{CA115E02-0DBA-41FB-809B-0D203069893B}"
EndProject
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "EllieMain", "Ellie\EllieMain\EllieMain.csproj", "{4ABBAEE0-FEE4-4B49-9DE9-3DEF9929892F}"
EndProject
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "RobotDomain", "RobotDomain\RobotDomain.csproj", "{55EE5E75-DFA4-4266-B056-67CB9C0A0857}"
EndProject
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "GenericTests", "GenericTests\GenericTests.csproj", "{41CB9BD3-280C-4B96-9517-0BC8EC123E91}"
EndProject
'@
        git -C $root init -q
        git -C $root config core.autocrlf false
        git -C $root add .gitignore Mayday.sln Generic RobotDomain/Angle.cs RobotDomain/RobotDomain.csproj Ellie
        $root
    }

    # Writes a fixture into a run's results folder as coverlet and the TRX logger do: once in a GUID-named folder, and
    # a copy deeper down, under the TRX logger's own folder.
    function New-RunReport([string] $Fixture, [string] $Root, [string] $Folder) {
        $text = (Get-Content -Path (Join-Path $script:Fixtures $Fixture) -Raw).Replace('{{ROOT}}', $Root.TrimEnd('\').Replace('\', '\\'))
        foreach ($dir in [guid]::NewGuid().ToString(), 'user_HOST_2026-12-13_16_18_06/In/HOST') {
            New-Item -ItemType Directory -Force -Path (Join-Path $Folder $dir) | Out-Null
            Set-Content -Path (Join-Path $Folder "$dir/coverage.json") -Value $text
        }
        Join-Path $Folder ((Get-ChildItem -LiteralPath $Folder -Directory | Where-Object { $_.Name -match '^[0-9a-f-]{36}$' }).Name + '/coverage.json')
    }

    function Get-Line($Lines, [string] $Path, [int] $Line) { $Lines | Where-Object { $_.Path -eq $Path -and $_.Line -eq $Line } }
}

Describe 'Read-CoverletReport' {
    BeforeAll { $script:ScratchRepo = New-ScratchRepo }

    BeforeEach {
        $script:Root = Copy-Fixture $script:ScratchRepo (Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))")
        $script:Report = New-RunReport 'generic-run.json' $script:Root (Join-Path $TestDrive "run-$([guid]::NewGuid().ToString('N'))")
    }

    It 'GivenAbsoluteWindowsPathsUnderTheWorktreeRoot_WhenRead_ThenPathsAreRepoRelativeWithForwardSlashes' {
        # When: the root is given with forward slashes, as git prints it
        $result = Read-CoverletReport -Path $script:Report -RepoRoot $script:Root.Replace('\', '/')

        # Then
        $result.Lines | ForEach-Object { $_.Path } | Sort-Object -Unique | Should -Be @('Generic/Text.cs', 'RobotDomain/Angle.cs', 'RobotDomain/New.cs')
        (Get-Line $result.Lines 'Generic/Text.cs' 3).Assembly | Should -Be 'Generic'
    }

    It 'GivenGeneratedFilesAndFilesOutsideTheRepository_WhenRead_ThenTheirLinesAreDropped' {
        # When
        $result = Read-CoverletReport -Path $script:Report -RepoRoot $script:Root

        # Then
        $result.Lines | Where-Object { $_.Path -match 'obj/|Outside' } | Should -BeNullOrEmpty
    }

    It 'GivenAnUntrackedFileGitDoesNotIgnore_WhenRead_ThenItsLinesCount' {
        # When
        $result = Read-CoverletReport -Path $script:Report -RepoRoot $script:Root

        # Then: new code the push has not committed is measured too
        (Get-Line $result.Lines 'RobotDomain/New.cs' 2).Covered | Should -BeTrue
    }

    It 'GivenALineTwoMethodsReportAndOnlyOneHits_WhenRead_ThenItIsOneCoveredLine' {
        # When
        $result = Read-CoverletReport -Path $script:Report -RepoRoot $script:Root

        # Then: line 4 is in both the method and its lambda
        @(Get-Line $result.Lines 'Generic/Text.cs' 4) | Should -HaveCount 1
        (Get-Line $result.Lines 'Generic/Text.cs' 4).Covered | Should -BeTrue
        (Get-Line $result.Lines 'Generic/Text.cs' 5).Covered | Should -BeFalse
    }

    It 'GivenAnAssemblyWithNoCoverableLine_WhenRead_ThenItIsStillNamed' {
        # When
        $result = Read-CoverletReport -Path $script:Report -RepoRoot $script:Root

        # Then
        $result.Assemblies | Should -Be @('Generic', 'RobotDomain', 'Interfaces')
    }
}

Describe 'Merge-Coverage' {
    It 'GivenTwoRunsReportingTheSameAssembly_WhenMerged_ThenLinesAreTheirUnionCoveredIfAnyRunHitThem' {
        # Given: two test projects' runs both report Generic
        $line = { param($path, $number, $covered) [pscustomobject]@{ Assembly = 'Generic'; Path = $path; Line = $number; Covered = $covered } }
        $runs = @(
            [pscustomobject]@{ Name = 'A'; Lines = @((& $line 'G.cs' 1 $true), (& $line 'G.cs' 2 $false)) }
            [pscustomobject]@{ Name = 'B'; Lines = @((& $line 'G.cs' 2 $true), (& $line 'G.cs' 1 $true), (& $line 'H.cs' 9 $false)) }
        )

        # When
        $merged = @(Merge-Coverage $runs)

        # Then
        $merged | ForEach-Object { "$($_.Path):$($_.Line)=$($_.CoveredBy -join '+')" } | Should -Be @('G.cs:1=A+B', 'G.cs:2=B', 'H.cs:9=')
        $merged | ForEach-Object { $_.Assembly } | Sort-Object -Unique | Should -Be 'Generic'
    }

    It 'GivenNoRun_WhenMerged_ThenNoLine' {
        # When / Then
        @(Merge-Coverage @()) | Should -HaveCount 0
    }
}

Describe 'Get-ProductionProjects' {
    It 'GivenTheRealSolution_WhenRead_ThenListsEveryProjectThatIsNotATestProject' {
        # When
        $projects = @(Get-ProductionProjects $script:RepoRoot)

        # Then: TestSupport is production code: every test depends on it
        $projects | ForEach-Object { "$($_.Name) $($_.Folder) $($_.Assembly)" } | Sort-Object | Should -Be @(
            'Dynamixel Dynamixel Dynamixel'
            'EllieMain Ellie/EllieMain EllieMain'
            'Generic Generic Generic'
            'Mayday Mayday/Mayday Mayday'
            'RobotDomain RobotDomain RobotDomain'
            'TestSupport TestSupport TestSupport'
        )
    }
}

Describe 'Invoke-CoverageReport' {
    BeforeAll { $script:ScratchRepo = New-ScratchRepo }

    BeforeEach {
        $script:Root = Copy-Fixture $script:ScratchRepo (Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))")
        $script:Results = Join-Path $TestDrive "results-$([guid]::NewGuid().ToString('N'))"
        $hardwareFree = Join-Path $script:Results 'run-0'
        $quarantined = Join-Path $script:Results 'run-1'
        $physical = Join-Path $script:Results 'run-2'
        New-RunReport 'generic-run.json' $script:Root $hardwareFree | Out-Null
        New-Item -ItemType Directory -Force -Path $quarantined | Out-Null
        New-RunReport 'physical-run.json' $script:Root $physical | Out-Null
        $script:Runs = @(
            [pscustomobject]@{ Name = 'Hardware-free tests in GenericTests'; Project = 'GenericTests'; Physical = $false; Quarantined = $false; Folder = $hardwareFree }
            [pscustomobject]@{ Name = 'Quarantined hardware-free tests in GenericTests'; Project = 'GenericTests'; Physical = $false; Quarantined = $true; Folder = $quarantined }
            [pscustomobject]@{ Name = 'Physical test T.Bus.Moves'; Project = 'GenericTests'; Physical = $true; Quarantined = $false; Folder = $physical }
        )
    }

    It 'GivenHardwareFreeQuarantinedAndPhysicalRuns_WhenReported_ThenPrintsCountsPerProjectForBothSetsAndTheReportPath' {
        # When
        $output = @(Invoke-CoverageReport -RepoRoot $script:Root -ResultsDir $script:Results -Runs $script:Runs 6>&1 | ForEach-Object { "$_" })

        # Then: the quarantined run, which left no report, is not read; RobotDomain/Angle.cs:7 only a physical run covers
        $reportPath = Join-Path $script:Results 'coverage/report.txt'
        $output | Should -Be @(
            '== C# coverage (report only: coverage never fails the gate)'
            '   Project      Hardware-free           Merged'
            '   Generic      2/3 (66.7%)             2/3 (66.7%)'
            '   EllieMain    not measured            not measured'
            '   RobotDomain  1/3 (33.3%)             2/3 (66.7%)'
            '   Not measured (no test run reports its assembly): EllieMain'
            "   Full report: $reportPath"
        )
    }

    It 'GivenRuns_WhenReported_ThenTheReportListsEveryCoverableLineWithItsRunsAndEndsWithTheSummary' {
        # When
        Invoke-CoverageReport -RepoRoot $script:Root -ResultsDir $script:Results -Runs $script:Runs 6>$null

        # Then
        $report = @(Get-Content -Path (Join-Path $script:Results 'coverage/report.txt'))
        $report | Should -Contain 'Generic/Text.cs:3 [Generic] covered by: Hardware-free tests in GenericTests'
        $report | Should -Contain 'Generic/Text.cs:5 [Generic] uncovered'
        $report | Should -Contain 'RobotDomain/Angle.cs:7 [RobotDomain] covered by physical runs only: Physical test T.Bus.Moves'
        $report[-1] | Should -Match 'Full report: '
    }

    It 'GivenARunThatIsNotQuarantinedLeftNoCoverageReport_WhenReported_ThenThrowsNamingTheRun' {
        # Given
        Remove-Item -Recurse -Force -Path $script:Runs[2].Folder

        # When / Then: a run that is not measured would make covered code look uncovered
        { Invoke-CoverageReport -RepoRoot $script:Root -ResultsDir $script:Results -Runs $script:Runs 6>$null } |
            Should -Throw '*Physical test T.Bus.Moves*coverage report*found 0*'
    }
}

Describe 'coverage.runsettings' {
    BeforeAll {
        $script:Settings = [xml](Get-Content -Path (Join-Path $script:RepoRoot 'coverage.runsettings') -Raw)
        $script:Collectors = @($script:Settings.RunSettings.DataCollectionRunSettings.DataCollectors.DataCollector)
    }

    It 'GivenTheRunsettings_WhenRead_ThenItConfiguresOnlyCoverletWithJsonSingleHitAndNoTestAssembly' {
        # When
        $configuration = $script:Collectors[0].Configuration

        # Then: exactly these settings, so no exclusion, include filter or other way to hide code fits in
        $script:Collectors | Should -HaveCount 1
        $script:Collectors[0].friendlyName | Should -Be 'XPlat code coverage'
        @($configuration.ChildNodes | Where-Object { $_.NodeType -eq 'Element' } | ForEach-Object { $_.LocalName }) |
            Should -Be @('Format', 'SingleHit', 'IncludeTestAssembly')
        $configuration.Format | Should -Be 'json'
        $configuration.SingleHit | Should -Be 'true'
        $configuration.IncludeTestAssembly | Should -Be 'false'
    }

    It 'GivenTheRunsettings_WhenSearchedForExclusions_ThenNamesNoExcludeSettingAnywhere' {
        # When
        $text = Get-Content -Path (Join-Path $script:RepoRoot 'coverage.runsettings') -Raw

        # Then: Exclude, ExcludeByFile, ExcludeByAttribute and the like, also outside the collector's configuration
        ($text -replace '(?s)<!--.*?-->', '') | Should -Not -Match '<\w*Exclude'
    }

    It 'GivenTheRepository_WhenItsRunsettingsAreListed_ThenCoverageRunsettingsIsTheOnlyOne' {
        # When
        $files = @(git -C $script:RepoRoot ls-files --cached --others --exclude-standard '*.runsettings')

        # Then
        $files | Should -Be @('coverage.runsettings')
    }
}

Describe 'Get-BranchDiff' {
    It 'GivenAGitConfigWith<Setting>_WhenTheBranchDiffIsRead_ThenTheLineMapStillFindsTheChangedLine' -ForEach @(
        @{ Setting = 'diff.noprefix' }, @{ Setting = 'diff.mnemonicPrefix' }
    ) {
        # Given: a user's git configuration that changes the a/ and b/ prefixes of git diff
        $root = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Force -Path (Join-Path $root 'Generic') | Out-Null
        $git = { $ErrorActionPreference = 'Continue'; git -C $root -c user.name=t -c user.email=t@t @args 2>&1 | Out-Null }
        & $git init -q
        & $git config core.autocrlf false
        & $git config $Setting true
        Set-Content -Path (Join-Path $root 'Generic/Text.cs') -Value (1..5 | ForEach-Object { "    int Line$_ = $_;" })
        & $git add -A
        & $git commit -q -m base
        $base = (git -C $root rev-parse HEAD).Trim()
        Set-Content -Path (Join-Path $root 'Generic/Text.cs') -Value (1..5 | ForEach-Object { if ($_ -eq 3) { '    int Line3 = 33;' } else { "    int Line$_ = $_;" } })

        # When
        $map = Get-ChangedLineMap -DiffText (Get-BranchDiff $root $base)

        # Then
        $map.Files.Keys | Should -Be @('Generic/Text.cs')
        @(1..5 | Where-Object { Test-NewLine $map.Files['Generic/Text.cs'] $_ }) | Should -Be @(3)
    }

    It 'GivenGitDiffFails_WhenTheBranchDiffIsRead_ThenThrowsInsteadOfReportingNoChangedLine' {
        # Given: a merge-base the repository does not have, so git diff exits non-zero
        $root = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Force -Path $root | Out-Null
        $git = { $ErrorActionPreference = 'Continue'; git -C $root -c user.name=t -c user.email=t@t @args 2>&1 | Out-Null }
        & $git init -q
        Set-Content -Path (Join-Path $root 'Text.cs') -Value 'int x = 1;'
        & $git add -A
        & $git commit -q -m base

        # When / Then: an empty diff would hold no line to diff coverage, so the check must not go on without one
        { Get-BranchDiff $root ('0' * 40) } | Should -Throw '*git diff against the merge-base*failed*'
    }
}

Describe 'Test-OnlyCoverletVersionChange' {
    It 'GivenAnUntrackedFile_WhenChecked_ThenItIsMoreThanAVersionChange' {
        # When / Then
        Test-OnlyCoverletVersionChange '' @('Generic/New.cs') | Should -BeFalse
    }

    It 'GivenNoChange_WhenChecked_ThenItIsNoVersionChange' {
        # When / Then
        Test-OnlyCoverletVersionChange '' @() | Should -BeFalse
    }
}

Describe 'Remove-StaleCoverageBaselines' {
    BeforeEach {
        $script:Cache = Join-Path $TestDrive "cache-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Force -Path $script:Cache | Out-Null
        # Seven entries, entry1 the newest and entry7 the oldest, each with the lock, log and results folder a
        # measurement leaves beside it.
        foreach ($age in 1..7) {
            $entry = Join-Path $script:Cache "entry$age.json"
            Set-Content -Path $entry -Value '{}'
            (Get-Item $entry).LastWriteTime = (Get-Date).AddHours(-$age)
            Set-Content -Path (Join-Path $script:Cache "entry$age.lock") -Value ''
            Set-Content -Path (Join-Path $script:Cache "entry$age.log") -Value 'log'
            New-Item -ItemType Directory -Force -Path (Join-Path $script:Cache "entry$age-results") | Out-Null
        }
        function Get-Names { @(Get-ChildItem -LiteralPath $script:Cache | ForEach-Object { $_.Name } | Sort-Object) }
    }

    It 'GivenSevenEntries_WhenPruned_ThenKeepsTheFiveNewestAndDeletesTheRestWithTheirLockLogAndResults' {
        # When
        Remove-StaleCoverageBaselines -CacheDir $script:Cache

        # Then
        Get-Names | Should -Be @(1..5 | ForEach-Object { "entry$_-results"; "entry$_.json"; "entry$_.lock"; "entry$_.log" } | Sort-Object)
    }

    It 'GivenAnOldEntryWhoseLockIsHeld_WhenPruned_ThenKeepsIt' {
        # Given: a measurement holds the oldest entry's lock
        $lock = Open-CoverageBaselineLock (Join-Path $script:Cache 'entry7.lock')
        try {
            # When
            Remove-StaleCoverageBaselines -CacheDir $script:Cache
        }
        finally { $lock.Dispose() }

        # Then
        Join-Path $script:Cache 'entry7.json' | Should -Exist
        Join-Path $script:Cache 'entry6.json' | Should -Not -Exist
    }

    It 'GivenKeysThatNeverGotAnEntry_WhenPruned_ThenDeletesTheFilesOfThoseOlderThanEveryKeptEntry' {
        # Given: a commit that did not build before the kept entries, and one that did not build after
        foreach ($name in 'old', 'new') {
            foreach ($extension in 'lock', 'log', 'unavailable') { Set-Content -Path (Join-Path $script:Cache "$name.$extension") -Value 'why' }
        }
        Get-ChildItem -LiteralPath $script:Cache -Filter 'old.*' | ForEach-Object { $_.LastWriteTime = (Get-Date).AddDays(-1) }

        # When
        Remove-StaleCoverageBaselines -CacheDir $script:Cache

        # Then
        Get-Names | Where-Object { $_ -like 'old.*' } | Should -BeNullOrEmpty
        Get-Names | Where-Object { $_ -like 'new.*' } | Should -HaveCount 3
    }

    It 'GivenAMissingCacheFolder_WhenPruned_ThenDoesNothing' {
        { Remove-StaleCoverageBaselines -CacheDir (Join-Path $TestDrive 'no-such-cache') } | Should -Not -Throw
    }
}
