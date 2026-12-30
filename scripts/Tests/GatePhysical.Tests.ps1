#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/gate.ps1 -Physical: its checks before driving the robot, and how it runs and judges the robot's
# tests.
#
# Each test gets a scratch git repository and runs the gate through a wrapper script, in this session (ScriptTestSupport.ps1);
# a few run it in a child PowerShell, as the pre-push hook does. The build is replaced with a command that appends to a
# log, and the robot's tests are listed and run by fakes that log every run and report as a scenario says
# (GateTestSupport.ps1), so nothing compiles and nothing moves. Names follow the repo's Given/When/Then convention.

BeforeAll {
    . (Join-Path $PSScriptRoot 'GateTestSupport.ps1')
}

Describe 'gate.ps1 -Physical' {
    BeforeEach {
        $script:Repo = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
        New-Item -ItemType Directory -Path $script:Repo | Out-Null
        git -C $script:Repo init -q
        Set-Content -Path (Join-Path $script:Repo 'Code.cs') -Value 'class A {}'
    }

    It 'GivenRatchetFails_WhenRun_ThenFailsBeforeBuildingOrTesting' {
        # When
        $result = Invoke-PhysicalGate -Ratchet 'Write-Host "Quarantine ratchet: X is now quarantined"; $global:LASTEXITCODE = 1'

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'X is now quarantined'
        Get-Steps | Should -BeNullOrEmpty
    }

    It 'GivenDefaultRatchetCommand_WhenInspected_ThenComparesWithOriginMaster' {
        # Given
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:Gate, [ref]$null, [ref]$null)
        $ratchet = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'RatchetCommand' }

        # When
        $default = $ratchet.DefaultValue.Extent.Text

        # Then
        $default | Should -Match 'quarantine-ratchet\.ps1'
        $default | Should -Match '-Upstream origin/master'
    }

    It 'GivenRobotNotClearToMove_WhenRun_ThenFailsNamingTheFlagBeforeBuilding' {
        # When
        $result = Invoke-PhysicalGate -ClearToMove "'False'"

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match "MAYDAY_ROBOT_IS_CLEAR_TO_MOVE is 'False'"
        Get-Steps | Should -BeNullOrEmpty
    }

    It 'GivenClearToMoveFlagMissing_WhenRun_ThenFails' {
        # When
        $result = Invoke-PhysicalGate -ClearToMove '$null'

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'MAYDAY_ROBOT_IS_CLEAR_TO_MOVE'
    }

    It 'GivenRobotNotConnected_WhenRun_ThenFailsSayingSoBeforeBuilding' {
        # When
        $result = Invoke-PhysicalGate -Connected 'Write-Host "Robot not connected: no adapter"; $global:LASTEXITCODE = 1'

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Robot not connected'
        Get-Steps | Should -BeNullOrEmpty
    }

    It 'GivenBaselineHolds_WhenRun_ThenRunsHardwareFreeQuarantinedAndEachPhysicalMethodAlone' {
        # When
        $result = Invoke-PhysicalGate

        # Then: a theory listed once per case runs once, as its method
        $result.ExitCode | Should -Be 0
        Get-Runs | Should -Be @($script:HardwareFree, $script:QuarantinedHardwareFree,
            'FullyQualifiedName=T.Bus.Moves', 'FullyQualifiedName=T.Leg.Transform')
        (Get-Steps)[0] | Should -Be 'build Release'
    }

    It 'GivenNoPhysicalTestListed_WhenRun_ThenFailsInsteadOfPassingWithoutTheRobot' {
        # Given: a listing that matches nothing, as a changed test platform output format would give
        $scenario = New-Scenario
        $scenario.lists[$script:PhysicalList] = @()

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'No physical test is listed'
        Get-Runs | Should -BeNullOrEmpty
    }

    It 'GivenTwoProjectsAndOnlyTheSecondListsAPhysicalTest_WhenRun_ThenRunsItWithItsProjectAndPasses' {
        # Given: most test projects have no physical test
        $scenario = New-Scenario
        $scenario.lists[$script:PhysicalList] = @()
        $scenario.lists[$script:QuarantinedPhysicalList] = @()
        $scenario.lists["B/BTests.csproj|$script:PhysicalList"] = @('T.Bus.Moves')

        # When
        $result = Invoke-PhysicalGate $scenario -Projects 'A/ATests.csproj', 'B/BTests.csproj'

        # Then: each project runs its hardware-free sets, and the physical method runs once, with its own project
        $result.ExitCode | Should -Be 0
        $runs = @(Get-Steps | Where-Object { $_ -like 'run *' })
        $runs | Where-Object { $_ -like 'run FullyQualifiedName=T.Bus.Moves *' } | Should -HaveCount 1
        $runs | Where-Object { $_ -like 'run FullyQualifiedName=T.Bus.Moves *' } | Should -Match 'project=B/BTests\.csproj'
        $runs | Where-Object { $_ -like "run $script:HardwareFree *" } | Should -HaveCount 2
        $runs | ForEach-Object { ($_ -split 'project=')[1] } | ForEach-Object {
            $project, $file = ($_ -replace ' robot=.*$', '') -split ' file='
            $file | Should -Match "^$([IO.Path]::GetFileNameWithoutExtension($project))-run-\d+\.trx$"
        }
    }

    It 'GivenTwoProjectsAndNeitherListsAPhysicalTest_WhenRun_ThenFailsInsteadOfPassingWithoutTheRobot' {
        # Given
        $scenario = New-Scenario
        $scenario.lists[$script:PhysicalList] = @()

        # When
        $result = Invoke-PhysicalGate $scenario -Projects 'A/ATests.csproj', 'B/BTests.csproj'

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'No physical test is listed'
        Get-Runs | Should -BeNullOrEmpty
    }

    It 'GivenListingTheQuarantinedPhysicalTestsFails_WhenRun_ThenFails' {
        # Given
        $scenario = New-Scenario
        $scenario.listExits = @{ $script:QuarantinedPhysicalList = 3 }

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Listing the tests matching .* failed \(exit 3\)'
    }

    It 'GivenListingThePhysicalTestsThrows_WhenRun_ThenFailsWithItsMessage' {
        # Given
        $scenario = New-Scenario
        $scenario.listThrows = $script:QuarantinedPhysicalList

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'the listing broke'
        Get-Runs | Should -BeNullOrEmpty
    }

    It 'GivenTwoProjects_WhenRun_ThenListsAllTheirPhysicalTestsAtTheSameTime' {
        # Given: two projects, each listed with and without the quarantined tests; every listing waits for the others
        $scenario = New-Scenario
        $scenario.listTogether = 4

        # When
        $result = Invoke-PhysicalGate $scenario -Projects 'A/ATests.csproj', 'B/BTests.csproj'

        # Then
        $result.ExitCode | Should -Be 0
    }

    It 'GivenNoQuarantinedPhysicalTest_WhenRun_ThenPasses' {
        # Given: an empty quarantine is the goal, not a fault
        $scenario = New-Scenario
        $scenario.lists[$script:QuarantinedPhysicalList] = @()

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Be 0
    }

    It 'GivenPhysicalTestFails_WhenRun_ThenFailsNamingIt' {
        # Given
        $scenario = New-Scenario
        $scenario.runs['FullyQualifiedName=T.Bus.Moves'] = @(New-Result 'T.Bus.Moves' 'Failed')

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'FAILED T\.Bus\.Moves'
    }

    It 'GivenHardwareFreeTestFails_WhenRun_ThenStillRunsThePhysicalTestsAndReportsAll' {
        # Given
        $scenario = New-Scenario
        $scenario.runs[$script:HardwareFree] = @(New-Result 'T.Unit.Adds' 'Failed')

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'FAILED T\.Unit\.Adds'
        Get-Runs | Should -Contain 'FullyQualifiedName=T.Bus.Moves'
    }

    It 'GivenSkippedTest_WhenRun_ThenFailsListingIt' {
        # Given
        $scenario = New-Scenario
        $scenario.runs[$script:HardwareFree] = @((New-Result 'T.Unit.Adds'), (New-Result 'T.Unit.Later' 'NotExecuted'))

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'SKIPPED T\.Unit\.Later'
    }

    It 'GivenSkippedQuarantinedTest_WhenRun_ThenFailsListingIt' {
        # Given
        $scenario = New-Scenario
        $scenario.runs[$script:QuarantinedHardwareFree] = @(New-Result 'T.Unit.Broken' 'NotExecuted')

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.Output | Should -Match 'SKIPPED T\.Unit\.Broken'
        $result.ExitCode | Should -Not -Be 0
    }

    It 'GivenQuarantinedTestPasses_WhenRun_ThenFailsAskingToRemoveItsQuarantine' {
        # Given
        $scenario = New-Scenario
        $scenario.runs['FullyQualifiedName=T.Leg.Transform'] = @(
            (New-Result 'T.Leg.Transform(id: 0)'), (New-Result 'T.Leg.Transform(id: 1)'))

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'PASSES WHILE QUARANTINED T\.Leg\.Transform: remove its \[Quarantine\]'
    }

    It 'GivenPhysicalMethodRunMatchesNoTest_WhenRun_ThenFailsInsteadOfPassingWithoutTheRobot' {
        # Given: the listed name no longer matches the test's fully qualified name, so the run executes nothing,
        # exits 0 and writes an empty TRX file
        $scenario = New-Scenario
        $scenario.runs['FullyQualifiedName=T.Bus.Moves'] = @()

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Physical test T\.Bus\.Moves: no test executed'
    }

    It 'GivenQuarantinedPhysicalMethodRunMatchesNoTest_WhenRun_ThenFails' {
        # Given
        $scenario = New-Scenario
        $scenario.runs['FullyQualifiedName=T.Leg.Transform'] = @()

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Quarantined physical test T\.Leg\.Transform: no test executed'
    }

    It 'GivenTestHostCrashesWithoutReportingAFailure_WhenRun_ThenFails' {
        # Given
        $scenario = New-Scenario
        $scenario.runs['FullyQualifiedName=T.Bus.Moves'] = @()
        $scenario.exits = @{ 'FullyQualifiedName=T.Bus.Moves' = 2 }

        # When
        $result = Invoke-PhysicalGate $scenario

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'exit 2 with no failing test reported'
    }

    It 'GivenFailingTestsWriteToStderr_WhenRunWithRedirectedStreams_ThenStillJudgesAllRuns' {
        # Given: dotnet test reports a failing test on stderr, and the caller redirects the gate's streams
        $scenario = New-Scenario
        $scenario.stderr = $true

        # When
        $result = Invoke-PhysicalGate $scenario -Redirect '*>&1 | Out-Host' -InProcess

        # Then: the quarantined failure is expected, so the baseline still holds
        $result.ExitCode | Should -Be 0
        Get-Runs | Should -HaveCount 4
    }
}
