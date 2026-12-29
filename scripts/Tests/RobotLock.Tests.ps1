#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/robot-lock.ps1, scripts/robot-status.ps1 and how gate.ps1 -Physical holds the robot lock.
#
# The lock functions run in this process against a lock file in a scratch repository; a second holder in the same
# process is as excluded as one in another process, because the lock is an open file handle. Only the tests of a dead
# holder and of the gate start a process. Names follow the repo's Given/When/Then convention.

BeforeAll {
    . (Join-Path $PSScriptRoot '..\robot-lock.ps1')
    $script:StatusScript = Join-Path $PSScriptRoot '..\robot-status.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:LockScript = Join-Path $PSScriptRoot '..\robot-lock.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:Gate = Join-Path $PSScriptRoot '..\gate.ps1' | Resolve-Path | Select-Object -ExpandProperty Path

    function New-ScratchRepo {
        $repo = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $repo | Out-Null
        git -C $repo init -q -b robot-branch
        $repo
    }
}

Describe 'robot-lock.ps1' {
    BeforeEach {
        $script:Repo = New-ScratchRepo
        $script:Path = Get-RobotLockPath $script:Repo
        $script:Held = @()
    }

    AfterEach { $script:Held | ForEach-Object { Exit-RobotLock $_ } }

    It 'GivenALinkedWorktree_WhenGetRobotLockPath_ThenItIsTheMainCheckoutsLock' {
        # Given
        git -C $script:Repo -c user.name=t -c user.email=t@t commit -q --allow-empty -m first
        $worktree = Join-Path $TestDrive "worktree-$([guid]::NewGuid().ToString('N'))"
        git -C $script:Repo worktree add -q $worktree 2>$null

        # When
        $path = Get-RobotLockPath $worktree

        # Then
        $path | Should -Be $script:Path
        $path | Should -BeLike '*\.git\robot.lock'
    }

    It 'GivenNoHolder_WhenEntered_ThenStatusIsBusyNamingPurposeBranchAndProcess' {
        # When
        $script:Held += Enter-RobotLock -Purpose 'gate: 2 physical test runs' -RepoRoot $script:Repo -Path $script:Path

        # Then
        $status = Get-RobotLockStatus $script:Path
        $status.Busy | Should -BeTrue
        $status.Record.Purpose | Should -Be 'gate: 2 physical test runs'
        $status.Record.Branch | Should -Be 'robot-branch'
        $status.Record.Pid | Should -Be $PID
    }

    It 'GivenAReleasedHolder_WhenEntered_ThenTheLockIsNeverHeldWhileItStillNamesThePreviousHolder' {
        # Given: git, the slow part of building the record, notes whether the lock is already held when it runs
        Exit-RobotLock (Enter-RobotLock -Purpose 'first session' -RepoRoot $script:Repo -Path $script:Path)
        $script:HeldDuringGit = @()
        Mock git {
            $probe = Open-RobotLockFile $script:Path
            if ($probe) { $probe.Dispose() }
            $script:HeldDuringGit += -not $probe
            'answer'
        }

        # When
        $script:Held += Enter-RobotLock -Purpose 'second session' -RepoRoot $script:Repo -Path $script:Path

        # Then
        $script:HeldDuringGit | Should -Not -BeNullOrEmpty
        $script:HeldDuringGit | Should -Not -Contain $true
    }

    It 'GivenAHolder_WhenAnotherEntersWithATimeout_ThenItSaysWhoHoldsItAndFailsAfterTheTimeout' {
        # Given
        $script:Held += Enter-RobotLock -Purpose 'first session' -RepoRoot $script:Repo -Path $script:Path
        $timer = [Diagnostics.Stopwatch]::StartNew()

        # When
        $waited = { Enter-RobotLock -Purpose 'second session' -RepoRoot $script:Repo -Path $script:Path `
                -Timeout ([TimeSpan]::FromMilliseconds(300)) -PollInterval ([TimeSpan]::FromMilliseconds(50)) } |
            Should -Throw -PassThru

        # Then
        $timer.Elapsed.TotalMilliseconds | Should -BeGreaterOrEqual 300
        $waited.Exception.Message | Should -Match "Robot still busy after .* held by first session on robot-branch .*pid $PID"
        (Get-RobotLockStatus $script:Path).Record.Purpose | Should -Be 'first session'
    }

    It 'GivenAHolder_WhenItReleasesWhileAnotherWaits_ThenTheWaiterTakesTheLock' {
        # Given: a second runspace waits, as a second session would
        $first = Enter-RobotLock -Purpose 'first session' -RepoRoot $script:Repo -Path $script:Path
        $waiter = [powershell]::Create()
        $waiter.AddScript(". '$script:LockScript'; `$l = Enter-RobotLock -Purpose 'second session' -RepoRoot '$script:Repo' " +
            "-Path '$script:Path' -Timeout ([TimeSpan]::FromSeconds(10)) -PollInterval ([TimeSpan]::FromMilliseconds(50)); " +
            "`$l.Record.Purpose; Exit-RobotLock `$l") | Out-Null
        $handle = $waiter.BeginInvoke()
        Start-Sleep -Milliseconds 200
        $handle.IsCompleted | Should -BeFalse

        # When
        Exit-RobotLock $first

        # Then
        $taken = $waiter.EndInvoke($handle)
        $waiter.Dispose()
        $taken | Should -Be 'second session'
    }

    It 'GivenAHeldLockReleased_WhenStatusRead_ThenFreeNamingTheLastHolderAndWhenItLetGo' {
        # Given
        Exit-RobotLock (Enter-RobotLock -Purpose 'gate: 1 physical test runs' -RepoRoot $script:Repo -Path $script:Path)

        # When
        $status = Get-RobotLockStatus $script:Path

        # Then
        $status.Busy | Should -BeFalse
        $status.Record.Purpose | Should -Be 'gate: 1 physical test runs'
        $status.Record.Released | Should -Not -BeNullOrEmpty
    }

    It 'GivenAReleasedLock_WhenStatusRead_ThenFreeWithoutOpeningTheLockForWriting' {
        # Given: a reader that lets nobody open the file for writing. Opening it so would make a gate that takes the
        # lock at that moment find it busy.
        Exit-RobotLock (Enter-RobotLock -Purpose 'hand run' -RepoRoot $script:Repo -Path $script:Path)
        $reader = [IO.FileStream]::new($script:Path, 'Open', 'Read', 'Read')

        # When
        try { $status = Get-RobotLockStatus $script:Path } finally { $reader.Dispose() }

        # Then
        $status.Busy | Should -BeFalse
    }

    It 'GivenTheHoldersProcessEnded_WhenEntered_ThenTakesTheLockOver' {
        # Given: another process holds the lock until it is killed
        $holder = Start-Process -FilePath powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command',
            ". '$script:LockScript'; `$l = Enter-RobotLock -Purpose 'crashing session' -RepoRoot '$script:Repo' -Path '$script:Path'; Start-Sleep 60"
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        while (-not ((Get-RobotLockStatus $script:Path).Record.Pid -eq $holder.Id) -and [DateTime]::UtcNow -lt $deadline) {
            Start-Sleep -Milliseconds 100
        }
        (Get-RobotLockStatus $script:Path).Busy | Should -BeTrue
        $holder.Kill()
        $holder.WaitForExit()

        # When
        $script:Held += Enter-RobotLock -Purpose 'next session' -RepoRoot $script:Repo -Path $script:Path -Timeout ([TimeSpan]::FromSeconds(5))

        # Then
        (Get-RobotLockStatus $script:Path).Record.Purpose | Should -Be 'next session'
    }

    It 'GivenNothingHeldYet_WhenRobotStatusRuns_ThenSaysFree' {
        # When
        $text = & $script:StatusScript -RepoRoot $script:Repo

        # Then
        $text | Should -Be 'Robot free. No holder recorded yet.'
        & $script:StatusScript -RepoRoot $script:Repo -Short | Should -Be 'robot: free'
    }

    It 'GivenAHolder_WhenRobotStatusRuns_ThenSaysBusyNamingTheHolder' {
        # Given
        $script:Held += Enter-RobotLock -Purpose 'gate: 3 physical test runs' -RepoRoot $script:Repo -Path $script:Path

        # When
        $text = & $script:StatusScript -RepoRoot $script:Repo

        # Then
        $text | Should -Match "^Robot busy: held by gate: 3 physical test runs on robot-branch in .* \(pid $PID, since \d\d:\d\d:\d\d\)\.$"
        & $script:StatusScript -RepoRoot $script:Repo -Short | Should -Be 'robot: busy, gate: 3 physical test runs on robot-branch (0 min)'
    }

    It 'GivenAReleasedHolder_WhenRobotStatusRuns_ThenSaysFreeNamingTheLastHolder' {
        # Given
        Exit-RobotLock (Enter-RobotLock -Purpose 'hand run' -RepoRoot $script:Repo -Path $script:Path)

        # When
        $text = & $script:StatusScript -RepoRoot $script:Repo

        # Then
        $text | Should -Match '^Robot free\. Last held by hand run on robot-branch .* until \d\d:\d\d:\d\d\.$'
    }

    It 'GivenAScriptBlock_WhenInvokedWithRobotLock_ThenHoldsTheLockWhileItRunsAndReleasesItAfter' {
        # When
        $during = Invoke-WithRobotLock -Purpose 'hand run' -RepoRoot $script:Repo -Path $script:Path -ScriptBlock {
            (Get-RobotLockStatus $script:Path).Busy
        }

        # Then
        $during | Should -BeTrue
        (Get-RobotLockStatus $script:Path).Busy | Should -BeFalse
    }
}

Describe 'gate.ps1 -Physical with the robot lock' {
    BeforeAll {
        # Logs each step with whether the robot lock is held at that moment, and passes every run.
        $script:FakeRun = Join-Path $TestDrive 'fake-run.ps1'
        Set-Content -Path $script:FakeRun -Value @'
param($Filter, $ResultsFile, $Log, $LockPath)
Add-Content -Path $Log -Value "run $Filter busy=$((Get-RobotLockStatus $LockPath).Busy)"
# The quarantined run finds no test, the others one passing test.
$row = if ($Filter -like 'Quarantine=true*') { '' }
    elseif ($Filter -like 'FullyQualifiedName=*') { "<UnitTestResult testName=`"$($Filter.Substring(19))`" outcome=`"Passed`" />" }
    else { '<UnitTestResult testName="T.Unit.Adds" outcome="Passed" />' }
New-Item -ItemType Directory -Force -Path (Split-Path $ResultsFile) | Out-Null
Set-Content -Path $ResultsFile -Value ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' +
    "$row</Results></TestRun>")
'@

        # Runs the physical gate in its own process, because it calls exit, with every expensive step faked. -InBuild is
        # code the fake build runs after it has logged.
        function Invoke-PhysicalGate([string] $Timeout = '00:15:00', [string] $InBuild = '') {
            $wrapper = Join-Path $TestDrive "wrapper-$([guid]::NewGuid().ToString('N')).ps1"
            Set-Content -Path $wrapper -Value @"
. '$script:LockScript'
& '$script:Gate' -RepoRoot '$script:Repo' -Physical -TestProjects 'Only/OnlyTests.csproj' -RobotLockTimeout '$Timeout' ``
    -BuildCommand { Add-Content -Path '$script:Log' -Value "build busy=`$((Get-RobotLockStatus '$script:Path').Busy)"; $InBuild } ``
    -ScriptTestCommand { } -RatchetCommand { `$global:LASTEXITCODE = 0 } -ClearToMoveCommand { 'True' } ``
    -ConnectedCommand { Add-Content -Path '$script:Log' -Value "connected busy=`$((Get-RobotLockStatus '$script:Path').Busy)" } ``
    -ListTestsCommand { param(`$p, `$c, `$f) if (`$f -eq 'Tier=Physical&Quarantine!=true') { 'T.Bus.Moves' } } ``
    -TestRunCommand { param(`$p, `$c, `$f, `$r) & '$script:FakeRun' `$f `$r '$script:Log' '$script:Path' } ``
    -CoverageCommand { }
exit `$LASTEXITCODE
"@
            $ErrorActionPreference = 'Continue'
            $output = '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper 2>&1 | ForEach-Object { "$_" } | Out-String
            [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
        }

        function Get-Steps { if (Test-Path $script:Log) { @(Get-Content $script:Log) } else { @() } }
    }

    BeforeEach {
        $script:Repo = New-ScratchRepo
        $script:Path = Get-RobotLockPath $script:Repo
        $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
        Set-Content -Path (Join-Path $script:Repo 'Code.cs') -Value 'class A {}'
    }

    It 'GivenTheRobotIsFree_WhenRun_ThenHoldsTheLockForTheConnectedCheckAndThePhysicalRunsOnly' {
        # When
        $result = Invoke-PhysicalGate

        # Then
        $result.ExitCode | Should -Be 0 -Because $result.Output
        Get-Steps | Should -Be @(
            'connected busy=True'
            'build busy=False'
            'run Quarantine!=true&Tier!=Physical&Tier!=Manual busy=False'
            'run Quarantine=true&Tier!=Physical&Tier!=Manual busy=False'
            'run FullyQualifiedName=T.Bus.Moves busy=True')
        $status = Get-RobotLockStatus $script:Path
        $status.Busy | Should -BeFalse
        $status.Record.Purpose | Should -Be 'gate: 1 physical test runs'
    }

    It 'GivenAnotherSessionHoldsTheRobot_WhenRun_ThenWaitsNamingItAndFailsAfterTheTimeoutWithoutTouchingTheRobot' {
        # Given
        $other = Enter-RobotLock -Purpose 'other session' -RepoRoot $script:Repo -Path $script:Path

        try {
            # When
            $result = Invoke-PhysicalGate -Timeout '00:00:01'
        }
        finally { Exit-RobotLock $other }

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match "Robot busy: held by other session on robot-branch .*pid $PID"
        $result.Output | Should -Match 'Robot still busy after'
        Get-Steps | Should -BeNullOrEmpty
    }

    It 'GivenAnotherSessionTakesTheRobotDuringTheBuild_WhenRun_ThenFailsWithoutRunningThePhysicalTests' {
        # When: the lock taken in the build is held until the gate's process ends
        $result = Invoke-PhysicalGate -Timeout '00:00:01' `
            -InBuild "`$global:Other = Enter-RobotLock -Purpose 'other session' -RepoRoot '$script:Repo' -Path '$script:Path'"

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Physical tests not run: Robot still busy after .* held by other session'
        Get-Steps | Should -Be @(
            'connected busy=True'
            'build busy=False'
            'run Quarantine!=true&Tier!=Physical&Tier!=Manual busy=True'
            'run Quarantine=true&Tier!=Physical&Tier!=Manual busy=True')
    }
}
