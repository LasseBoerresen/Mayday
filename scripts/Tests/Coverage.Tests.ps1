#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/coverage.ps1 and coverage.runsettings.
#
# coverage.ps1 is dot-sourced, as gate.ps1 does. The coverlet reports come from fixtures in fixtures/coverage, whose
# {{ROOT}} is replaced by a scratch git repository's root, the way coverlet writes the absolute paths of the worktree
# it ran in. Names follow the repo's Given/When/Then convention.

BeforeAll {
    $script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:Fixtures = Join-Path $PSScriptRoot 'fixtures\coverage'
    . (Join-Path $PSScriptRoot '..\coverage.ps1')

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
    BeforeEach {
        $script:Root = New-ScratchRepo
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
    BeforeEach {
        $script:Root = New-ScratchRepo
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

Describe 'Invoke-CoverageCheck' {
    BeforeAll {
        $script:TestProject = 'GenericTests/GenericTests.csproj'
        $script:RunName = "Hardware-free tests in $script:TestProject"

        # A coverlet JSON report of Generic.dll for files under Root. Lines: repo-relative path -> @{ line = hits }.
        function New-CoverletJson([string] $Root, [hashtable] $Lines) {
            $files = [ordered]@{}
            foreach ($path in $Lines.Keys) {
                $hits = [ordered]@{}
                foreach ($line in ($Lines[$path].Keys | Sort-Object)) { $hits["$line"] = $Lines[$path][$line] }
                $files["$($Root.TrimEnd('\'))\$($path.Replace('/', '\'))"] = @{ 'Generic.Text' = @{ 'M' = @{ Lines = $hits; Branches = @() } } }
            }
            @{ 'Generic.dll' = $files } | ConvertTo-Json -Depth 8
        }

        # Writes a report where coverlet does: in a GUID-named folder inside the run's results folder.
        function Set-RunCoverage([string] $Root, [string] $Folder, [hashtable] $Lines) {
            $dir = Join-Path $Folder ([guid]::NewGuid().ToString())
            New-Item -ItemType Directory -Force -Path $dir | Out-Null
            Set-Content -Path (Join-Path $dir 'coverage.json') -Value (New-CoverletJson $Root $Lines)
        }

        function Set-CoverletVersion([string] $Root, [string] $Version) {
            $obj = Join-Path $Root 'GenericTests/obj'
            New-Item -ItemType Directory -Force -Path $obj | Out-Null
            Set-Content -Path (Join-Path $obj 'project.assets.json') -Value (@{ libraries = @{ "coverlet.collector/$Version" = @{}; 'xunit/2.9.3' = @{} } } | ConvertTo-Json -Depth 4)
        }

        function Invoke-Git([string] $Root) {
            $ErrorActionPreference = 'Continue'
            git -C $Root -c user.name=t -c user.email=t@t @args 2>&1 | Out-Null
        }

        # A repository whose origin/master is one commit: Generic/Text.cs with 8 lines, its test project and the
        # coverage tooling the baseline key hashes. The branch's coverlet resolves 6.0.4, as the merge-base's does.
        function New-RatchetRepo {
            $root = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
            foreach ($dir in 'Generic', 'GenericTests', 'scripts', 'quality-gates') { New-Item -ItemType Directory -Force -Path (Join-Path $root $dir) | Out-Null }
            Copy-Item (Join-Path $script:RepoRoot 'coverage.runsettings') $root
            Copy-Item (Join-Path $script:RepoRoot 'scripts/coverage.ps1') (Join-Path $root 'scripts')
            Copy-Item (Join-Path $script:RepoRoot 'quality-gates/coverage-ratchet.ps1') (Join-Path $root 'quality-gates')
            Set-Content -Path (Join-Path $root '.gitignore') -Value 'obj/', 'bin/'
            Set-Content -Path (Join-Path $root 'Generic/Generic.csproj') -Value '<Project Sdk="Microsoft.NET.Sdk" />'
            Set-Content -Path (Join-Path $root 'Generic/Text.cs') -Value (1..8 | ForEach-Object { "    int Line$_ = $_;" })
            Set-Content -Path (Join-Path $root $script:TestProject) -Value @(
                '<Project Sdk="Microsoft.NET.Sdk">', '  <ItemGroup>'
                '    <PackageReference Include="coverlet.collector" Version="6.0.4" />'
                '  </ItemGroup>', '</Project>')
            Set-Content -Path (Join-Path $root 'Mayday.sln') -Value @'
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Generic", "Generic\Generic.csproj", "{5BA9A8F3-756D-4275-ACA5-70315632AA65}"
EndProject
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "GenericTests", "GenericTests\GenericTests.csproj", "{41CB9BD3-280C-4B96-9517-0BC8EC123E91}"
EndProject
'@
            Invoke-Git $root init -q
            Invoke-Git $root config core.autocrlf false
            Invoke-Git $root add -A
            Invoke-Git $root commit -q -m base
            Invoke-Git $root update-ref refs/remotes/origin/master HEAD
            Set-CoverletVersion $root '6.0.4'
            $root
        }

        # The merge-base's fakes read and log through $global:Base: the build's exit code, the coverlet version the
        # build resolves, the outcome of each test run in turn, and the coverage every passing run reports.
        function Reset-Base {
            $global:Base = @{
                BuildExit = 0; Coverlet = '6.0.4'; Outcomes = (New-Object System.Collections.Queue); Log = (New-Object System.Collections.Generic.List[string])
                Coverage = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0 } }
            }
        }
        $script:BaseBuild = {
            param($Root, $Configuration)
            $global:Base.Log.Add("build $Configuration")
            New-Item -ItemType Directory -Force -Path (Join-Path $Root 'GenericTests/obj') | Out-Null
            Set-Content -Path (Join-Path $Root 'GenericTests/obj/project.assets.json') -Value (@{ libraries = @{ "coverlet.collector/$($global:Base.Coverlet)" = @{} } } | ConvertTo-Json)
            $global:LASTEXITCODE = $global:Base.BuildExit
        }
        $script:BaseTestRun = {
            param($Root, $Project, $Configuration, $Filter, $ResultsFile, $Settings)
            $global:Base.Log.Add("test $Project $Filter settings=$(Split-Path -Leaf $Settings)")
            $outcome = if ($global:Base.Outcomes.Count) { $global:Base.Outcomes.Dequeue() } else { 'Passed' }
            New-Item -ItemType Directory -Force -Path (Split-Path $ResultsFile) | Out-Null
            Set-Content -Path $ResultsFile -Value ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' +
                "<UnitTestResult testName=`"T.Unit.Flaky`" outcome=`"$outcome`" /></Results></TestRun>")
            $dir = Join-Path (Split-Path $ResultsFile) ([guid]::NewGuid().ToString())
            New-Item -ItemType Directory -Force -Path $dir | Out-Null
            Set-Content -Path (Join-Path $dir 'coverage.json') -Value (New-CoverletJson $Root $global:Base.Coverage)
            $global:LASTEXITCODE = if ($outcome -eq 'Passed') { 0 } else { 1 }
        }

        # Runs the check on Root's branch, whose one hardware-free run reports Lines. Returns its exit code and output.
        function Invoke-Check([string] $Root, [hashtable] $Lines, [string] $Mode = 'Report', [string] $Sdk = '11.0.100') {
            $results = Join-Path $TestDrive "results-$([guid]::NewGuid().ToString('N'))"
            $folder = Join-Path $results 'run-0'
            Set-RunCoverage $Root $folder $Lines
            $runs = @([pscustomobject]@{ Name = $script:RunName; Project = $script:TestProject; Physical = $false; Quarantined = $false; Folder = $folder })
            $global:LASTEXITCODE = 0
            $output = @(Invoke-CoverageCheck -RepoRoot $Root -ResultsDir $results -Runs $runs -Mode $Mode `
                -SdkVersionCommand ([scriptblock]::Create("'$Sdk'")) -BaselineBuildCommand $script:BaseBuild `
                -BaselineTestRunCommand $script:BaseTestRun 6>&1 | ForEach-Object { "$_" })
            [pscustomobject]@{ ExitCode = $global:LASTEXITCODE; Output = $output -join "`n"; Report = (Get-Content -Raw (Join-Path $results 'coverage/report.txt')) }
        }

        function Get-CacheEntries([string] $Root) { @(Get-ChildItem -Path (Join-Path $Root '.git/coverage-baseline') -Filter '*.json' -ErrorAction SilentlyContinue) }

        function Get-Worktrees([string] $Root) { @(git -C $Root worktree list --porcelain | Where-Object { $_ -like 'worktree *' }) }

        # The branch's coverage when it changes nothing: the same as the merge-base's.
        $script:Same = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0 } }
        # Line 4 lost its test.
        $script:Dropped = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 0; 5 = 1; 6 = 0 } }
    }

    BeforeEach {
        Reset-Base
        $script:Root = New-RatchetRepo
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

        # When
        $result = Invoke-Check $script:Root $script:Dropped -Mode Enforce

        # Then: degrade, never block (owner decision): the fix for the merge-base is pushed against that merge-base
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'WARNING: baseline unavailable: T\.Unit\.Flaky fails twice at the merge-base [0-9a-f]{40}; no drop and coverability not checked'
        $result.Output | Should -Match 'Dropped lines: 0'
        Get-CacheEntries $script:Root | Should -HaveCount 0
        Get-Worktrees $script:Root | Should -HaveCount 1
        @(Get-ChildItem -Path ([IO.Path]::GetTempPath()) -Filter 'mayday-coverage-baseline-*' -Directory |
            Where-Object { $_.LastWriteTime -gt (Get-Date).AddMinutes(-1) -and (Test-Path (Join-Path $_.FullName 'Generic/Text.cs')) }) | Should -HaveCount 0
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
