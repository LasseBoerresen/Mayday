#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for when scripts/gate.ps1 leaves out the script tests a C# change cannot break (ADR 0024).
#
# Each test gets a scratch git repository and runs the gate in this session, with a script test command that logs the
# paths it is asked to run (GateTestSupport.ps1). Names follow the repo's Given/When/Then convention.

BeforeAll {
    . (Join-Path $PSScriptRoot 'GateTestSupport.ps1')

    $script:All = 'script tests: scripts/Tests, quality-gates/Tests'
    $script:ReadingTheSources = 'script tests: quality-gates/Tests/Wiring.Tests.ps1, scripts/Tests/TestProjects.Tests.ps1'
    $script:LogPaths = 'param($c, $paths) Add-Content -Path ''LOG'' -Value "script tests: $($paths -join '', '')"'

    function Get-ScriptTestRuns { @(Get-Steps | Where-Object { $_ -like 'script tests: *' }) }

    function Set-RepoFile([string] $Path, [string] $Content) {
        $full = Join-Path $script:Repo $Path
        New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
        Set-Content -Path $full -Value $Content
    }
}

Describe 'gate.ps1 and the script tests' {
    BeforeEach {
        $script:Repo = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
        New-Item -ItemType Directory -Path $script:Repo | Out-Null
        git -C $script:Repo init -q
        Set-RepoFile 'Code.cs' 'class A {}'
        Set-RepoFile 'scripts/tool.ps1' '1'
    }

    It 'GivenTheScriptTestsPassed_WhenOnlyCSharpAndDocumentationChange_ThenRunsOnlyThoseThatReadThem' {
        # Given
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null
        Set-RepoFile 'Code.cs' 'class A { int _b; }'
        Set-RepoFile 'New.cs' 'class B {}'
        Set-RepoFile 'Notes.md' 'notes'

        # When
        $result = Invoke-Gate -ScriptTest $script:LogPaths

        # Then: the C# itself is built and tested as always
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Only C# and documentation changed since the script tests last passed'
        Get-Steps | Should -Be @('build Release', 'test Release', $script:All, 'build Release', 'test Release', $script:ReadingTheSources)
    }

    It 'GivenTheScriptTestsPassed_When<Path>Changes_ThenRunsThemAll' -ForEach @(
        @{ Path = 'scripts/tool.ps1' }, @{ Path = 'Mayday.sln' }, @{ Path = 'Mayday/Mayday.csproj' }
        @{ Path = '.claude/settings.json' }, @{ Path = 'coverage.runsettings' }
        @{ Path = 'scripts/Tests/fixtures/Fixture.cs' }, @{ Path = 'quality-gates/Tests/Fixture.cs' }
    ) {
        # Given
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null
        Set-RepoFile $Path 'changed'

        # When
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null

        # Then
        Get-ScriptTestRuns | Should -Be @($script:All, $script:All)
    }

    It 'GivenTheScriptTestsPassed_WhenANonCSharpFileIsDeleted_ThenRunsThemAll' {
        # Given
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null
        Remove-Item (Join-Path $script:Repo 'scripts/tool.ps1')

        # When
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null

        # Then
        Get-ScriptTestRuns | Should -Be @($script:All, $script:All)
    }

    It 'GivenTheScriptTestsFailed_WhenCSharpChanges_ThenRunsThemAllAgain' {
        # Given
        Invoke-Gate -ScriptTest "$($script:LogPaths); cmd /c exit 1" | Out-Null
        Set-RepoFile 'Code.cs' 'class A { int _b; }'

        # When
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null

        # Then
        Get-ScriptTestRuns | Should -Be @($script:All, $script:All)
    }

    It 'GivenAScriptChangeWhoseTestsFailed_WhenCSharpChangesNext_ThenRunsThemAllAgain' {
        # Given: an earlier pass, then a script change that failed
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null
        Set-RepoFile 'scripts/tool.ps1' '2'
        Invoke-Gate -ScriptTest "$($script:LogPaths); cmd /c exit 1" | Out-Null
        Set-RepoFile 'Code.cs' 'class A { int _b; }'

        # When
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null

        # Then
        Get-ScriptTestRuns | Should -Be @($script:All, $script:All, $script:All)
    }

    It 'GivenOnlyCSharpChanged_WhenAScriptTestThatReadsItFails_ThenTheGateFails' {
        # Given
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null
        Set-RepoFile 'Code.cs' '#pragma warning disable CA1502'

        # When
        $result = Invoke-Gate -ScriptTest 'cmd /c exit 1'

        # Then
        $result.ExitCode | Should -Be 1
    }

    It 'GivenTheScriptTestsPassed_WhenForced_ThenRunsThemAll' {
        # Given
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null

        # When
        Invoke-Gate -ScriptTest $script:LogPaths -Force | Out-Null

        # Then
        Get-ScriptTestRuns | Should -Be @($script:All, $script:All)
    }

    It 'GivenTheScriptTestsPassed_WhenOnlyCSharpChangesAndRunPhysical_ThenThePrePushGateRunsThemAll' {
        # Given
        Invoke-Gate -ScriptTest $script:LogPaths | Out-Null
        Set-RepoFile 'Code.cs' 'class A { int _b; }'

        # When
        $result = Invoke-PhysicalGate -ScriptTest $script:LogPaths

        # Then
        $result.ExitCode | Should -Be 0
        Get-ScriptTestRuns | Should -Be @($script:All, $script:All)
    }

    It 'GivenTheFilesThatAlwaysRun_WhenLookedUpInThisRepository_ThenEachExists' {
        # Given
        $assignment = Select-String -Path $script:Gate -Pattern '^\$ScriptTestsReadingSources = (.+)$'
        $listed = @([regex]::Matches($assignment.Matches[0].Groups[1].Value, "'([^']+)'") | ForEach-Object { $_.Groups[1].Value })

        # Then
        $listed | Should -Not -BeNullOrEmpty
        $listed | ForEach-Object { Join-Path $PSScriptRoot "../../$_" | Should -Exist }
    }
}
