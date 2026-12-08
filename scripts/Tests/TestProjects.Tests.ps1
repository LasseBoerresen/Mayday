#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/test-projects.ps1 against the repository itself: the gate runs only the test projects it lists,
# so a test project that is in the solution but in neither list would never run. Names follow the repo's
# Given/When/Then convention.

BeforeAll {
    $script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path
    . (Join-Path $PSScriptRoot '..\test-projects.ps1')

    function ConvertTo-RepoPath([string] $Path) { $Path.Replace('\', '/') }
}

Describe 'test-projects.ps1' {
    It 'GivenTheSolution_WhenItsTestProjectsAreRead_ThenEachIsGatedOrExplicitlyUngated' {
        # Given
        $solution = Get-Content -Path (Join-Path $script:RepoRoot 'Mayday.sln') -Raw

        # When
        $inSolution = [regex]::Matches($solution, '"([^"]+Tests\.csproj)"') | ForEach-Object { ConvertTo-RepoPath $_.Groups[1].Value }
        $listed = @($GatedTestProjects) + @($UngatedTestProjects) | ForEach-Object { ConvertTo-RepoPath $_ }

        # Then
        $inSolution | Should -Not -BeNullOrEmpty
        $inSolution | Where-Object { $listed -notcontains $_ } | Should -BeNullOrEmpty
    }

    It 'GivenTheListedTestProjects_WhenChecked_ThenEachExistsAndNoneIsBothGatedAndUngated' {
        # When
        $missing = @($GatedTestProjects) + @($UngatedTestProjects) |
            Where-Object { -not (Test-Path (Join-Path $script:RepoRoot $_) -PathType Leaf) }
        $both = $GatedTestProjects | Where-Object { $UngatedTestProjects -contains $_ }

        # Then
        $GatedTestProjects | Should -Not -BeNullOrEmpty
        $missing | Should -BeNullOrEmpty
        $both | Should -BeNullOrEmpty
    }

    It 'GivenEllieMainTests_WhenTheGatedTestProjectsAreRead_ThenItIsGatedLast' {
        # Given: Ellie's tests mock the actuator driver and touch no hardware (Ellie/EllieMainTests/README.md).
        $ellie = 'Ellie/EllieMainTests/EllieMainTests.csproj'

        # When
        $gated = @($GatedTestProjects | ForEach-Object { ConvertTo-RepoPath $_ })

        # Then
        $gated[-1] | Should -Be $ellie
        @($UngatedTestProjects) | Should -Not -Contain $ellie
    }

    It 'GivenEachGatedTestProject_WhenItsClaudeMdIsRead_ThenItsFirstLineImportsTheTestConventions' {
        # When
        $wrong = foreach ($project in $GatedTestProjects) {
            $folder = Split-Path -Parent (Join-Path $script:RepoRoot $project)
            $claude = Join-Path $folder 'CLAUDE.md'
            $conventions = Join-Path $script:RepoRoot 'TestSupport/CLAUDE.md'
            $first = if (Test-Path $claude) { (Get-Content -Path $claude -TotalCount 1) } else { $null }
            $target = if ($first -match '^@(\S+)$') { Join-Path $folder $Matches[1] } else { $null }
            if (-not $target -or -not (Test-Path $target) -or
                (Resolve-Path $target).Path -ne (Resolve-Path $conventions).Path) {
                "$project ($first)"
            }
        }

        # Then
        $wrong | Should -BeNullOrEmpty
    }
}
