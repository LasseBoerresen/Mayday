#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/pre-push.ps1.
#
# Each test gets a copy of a scratch git repository with a master branch and a feature branch, and runs the hook with
# a fake gate that records its arguments, in this session (ScriptTestSupport.ps1); two run it in a child PowerShell, as
# git does. Names follow the repo's Given/When/Then convention.

BeforeAll {
    $script:PrePush = Join-Path $PSScriptRoot '..\pre-push.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
    . (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')

    # Runs the hook on the given pushed refs: in this session, or with -InProcess in a child powershell.
    function Invoke-PrePush([string[]] $RefLines, [switch] $InProcess) {
        $refs = ($RefLines | ForEach-Object { "'$_'" }) -join ', '
        $wrapper = Join-Path $TestDrive "wrapper-$([guid]::NewGuid().ToString('N')).ps1"
        Set-Content -Path $wrapper -Value @"
& '$script:PrePush' -RepoRoot '$script:Repo' -Upstream master -GateScript '$script:FakeGate' -RefLines @($refs)
exit `$LASTEXITCODE
"@
        if ($InProcess) {
            $ErrorActionPreference = 'Continue'
            $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper 2>&1 | ForEach-Object { "$_" } | Out-String
            $result = [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
        }
        else { $result = Invoke-InSession $wrapper }
        $result | Add-Member -PassThru -NotePropertyName GateRan -NotePropertyValue (Test-Path $script:GateLog)
    }

    # git warns on stderr, about line endings for one; run inside the gate with redirected streams, that line would be
    # a terminating error under the gate's Stop preference.
    function New-Commit([string] $Path, [string] $Content = 'x') {
        $ErrorActionPreference = 'Continue'
        $full = Join-Path $script:Repo $Path
        New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
        Set-Content -Path $full -Value $Content
        git -C $script:Repo add -A
        git -C $script:Repo commit -q -m "change $Path"
        git -C $script:Repo rev-parse HEAD
    }

    function Get-RefLine([string] $LocalSha, [string] $RemoteSha = ('0' * 40)) {
        "refs/heads/feature $LocalSha refs/heads/feature $RemoteSha"
    }
}

Describe 'pre-push.ps1' {
    BeforeAll {
        # Built once; each test works on a copy.
        $script:Repo = Join-Path $TestDrive 'fixture'
        New-Item -ItemType Directory -Path $script:Repo | Out-Null
        git -C $script:Repo init -q -b master
        git -C $script:Repo config user.email 'test@example.com'
        git -C $script:Repo config user.name 'Test'
        New-Commit 'Code.cs' | Out-Null
        git -C $script:Repo checkout -q -b feature
        $script:Fixture = $script:Repo
    }

    BeforeEach {
        $script:Repo = Copy-Fixture $script:Fixture (Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))")
        $script:GateLog = Join-Path $TestDrive "gate-$([guid]::NewGuid().ToString('N')).txt"
        $script:FakeGate = Join-Path $TestDrive "fake-gate-$([guid]::NewGuid().ToString('N')).ps1"
        Set-Content -Path $script:FakeGate -Value "Add-Content -Path '$script:GateLog' -Value (`$args -join ' '); exit 0"
    }

    It 'GivenNewBranchChangingOnlyDocumentation_WhenPushed_ThenPassesWithoutRunningTheGate' {
        # Given
        New-Commit 'README.md' | Out-Null
        New-Commit 'docs/adr/0001-x.txt' | Out-Null
        New-Commit 'knowledge/INDEX.txt' | Out-Null
        $sha = New-Commit 'Media/photo.png'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Documentation-only push'
        $result.GateRan | Should -BeFalse
    }

    It 'GivenNewBranchChangingCode_WhenPushed_ThenRunsThePhysicalGateInRelease' {
        # Given
        New-Commit 'README.md' | Out-Null
        $sha = New-Commit 'Code.cs' 'changed'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then
        $result.GateRan | Should -BeTrue
        Get-Content $script:GateLog | Should -Match '-Configuration Release -Physical'
    }

    It 'GivenNewBranchChangingCode_WhenPushed_ThenTheGateEnforcesTheCoverageRatchet' {
        # Given
        $sha = New-Commit 'Code.cs' 'changed'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then: uncovered changed C# and a coverage drop fail the push (ADR 0018)
        $result.GateRan | Should -BeTrue
        Get-Content $script:GateLog | Should -Match '-CoverageMode Enforce'
    }

    It 'GivenChangeToClaudeSettings_WhenPushed_ThenRunsTheGateBecauseHooksAreCode' {
        # Given
        $sha = New-Commit '.claude/settings.json' '{}'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then
        $result.GateRan | Should -BeTrue
    }

    It 'GivenRemoteAlreadyHasCodeChange_WhenPushingOnlyDocumentationOnTop_ThenSkipsTheGate' {
        # Given: the remote branch already has the code change, so only the new commit is pushed
        $remote = New-Commit 'Code.cs' 'changed'
        $sha = New-Commit 'Notes.md'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha $remote)

        # Then
        $result.GateRan | Should -BeFalse
    }

    It 'GivenOneDocumentationRefAndOneCodeRef_WhenPushedTogether_ThenRunsTheGate' {
        # Given
        $docs = New-Commit 'Notes.md'
        git -C $script:Repo checkout -q -b other master
        $code = New-Commit 'Other.cs'

        # When
        $result = Invoke-PrePush @((Get-RefLine $docs), "refs/heads/other $code refs/heads/other $('0' * 40)")

        # Then
        $result.GateRan | Should -BeTrue
    }

    It 'GivenRemoteBranchDeletion_WhenPushed_ThenSkipsTheGate' {
        # Given
        $deleted = "(delete) $('0' * 40) refs/heads/old $(git -C $script:Repo rev-parse master)"

        # When
        $result = Invoke-PrePush @($deleted)

        # Then
        $result.ExitCode | Should -Be 0
        $result.GateRan | Should -BeFalse
    }

    It 'GivenGateFails_WhenPushingCode_ThenFailsWithTheGatesExitCode' {
        # Given
        Set-Content -Path $script:FakeGate -Value 'exit 3'
        $sha = New-Commit 'Code.cs' 'changed'

        # When: in its own process, as git runs it
        $result = Invoke-PrePush (Get-RefLine $sha) -InProcess

        # Then
        $result.ExitCode | Should -Be 3
    }

    It 'GivenNoRefLineArrives_WhenRun_ThenRunsTheGateInsteadOfPassing' {
        # Given: git runs pre-push only with refs to send, so an empty list means its standard input did not arrive

        # When
        $result = Invoke-PrePush @()

        # Then
        $result.GateRan | Should -BeTrue
        $result.Output | Should -Match 'No pushed ref was read'
    }

    It 'GivenRefLinesOnStandardInput_WhenRunAsGitDoes_ThenReadsThem' {
        # Given: a documentation-only change, written to the hook's standard input as git does
        $sha = New-Commit 'Notes.md'
        $stdin = Join-Path $TestDrive "stdin-$([guid]::NewGuid().ToString('N')).txt"
        Set-Content -Path $stdin -Value (Get-RefLine $sha)

        # When
        $process = Start-Process -FilePath powershell -NoNewWindow -Wait -PassThru -RedirectStandardInput $stdin `
            -RedirectStandardOutput (Join-Path $TestDrive 'stdout.txt') -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass',
            '-File', "`"$script:PrePush`"", '-RepoRoot', "`"$script:Repo`"", '-Upstream', 'master', '-GateScript', "`"$script:FakeGate`""

        # Then: the ref was read, so the push is documentation-only and the gate does not run
        $process.ExitCode | Should -Be 0
        Test-Path $script:GateLog | Should -BeFalse
        Get-Content (Join-Path $TestDrive 'stdout.txt') -Raw | Should -Match 'Documentation-only push'
    }

    It 'GivenBranchChangingVisionAndCode_WhenPushed_ThenFailsWithoutRunningTheGate' {
        # Given
        New-Commit 'Mayday/VISION.md' | Out-Null
        $sha = New-Commit 'Code.cs' 'changed'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Match 'Mayday/VISION\.md'
        $result.Output | Should -Match 'Code\.cs'
        $result.GateRan | Should -BeFalse
    }

    It 'GivenBranchChangingVisionAndOtherDocumentation_WhenPushed_ThenFailsInsteadOfPassingAsDocumentationOnly' {
        # Given
        New-Commit 'VISION.md' | Out-Null
        $sha = New-Commit 'README.md'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.Output | Should -Not -Match 'Documentation-only push'
    }

    It 'GivenBranchMovingVisionAwayAndChangingCode_WhenPushed_ThenFails' {
        # Given: the vision file exists on master, and the branch moves it and changes code
        git -C $script:Repo checkout -q master
        New-Commit 'VISION.md' "# Vision`nA long enough text for git to see the move as a rename." | Out-Null
        git -C $script:Repo checkout -q -B feature
        New-Item -ItemType Directory -Path (Join-Path $script:Repo 'docs') | Out-Null
        git -C $script:Repo mv VISION.md docs/old-vision.md
        git -C $script:Repo commit -q -m 'move vision'
        $sha = New-Commit 'Code.cs' 'changed'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.GateRan | Should -BeFalse
    }

    It 'GivenBranchChangingOnlyVisionFiles_WhenPushed_ThenPassesAsDocumentationOnly' {
        # Given
        New-Commit 'VISION.md' | Out-Null
        $sha = New-Commit 'Ellie/VISION.md'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha)

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'Documentation-only push'
    }

    It 'GivenRemoteAlreadyHasVisionChange_WhenPushingCodeOnTop_ThenFails' {
        # Given: an earlier push sent the vision change, so only the code commit is pushed now
        $remote = New-Commit 'VISION.md'
        $sha = New-Commit 'Code.cs' 'changed'

        # When
        $result = Invoke-PrePush (Get-RefLine $sha $remote)

        # Then
        $result.ExitCode | Should -Not -Be 0
        $result.GateRan | Should -BeFalse
    }

    It 'GivenVisionChangeAlreadyOnUpstream_WhenBranchChangesCode_ThenRunsTheGate' {
        # Given: the vision change is on master, which the branch starts from
        git -C $script:Repo checkout -q master
        New-Commit 'VISION.md' | Out-Null
        git -C $script:Repo checkout -q -b later
        $sha = New-Commit 'Code.cs' 'changed'

        # When
        $result = Invoke-PrePush @("refs/heads/later $sha refs/heads/later $('0' * 40)")

        # Then
        $result.ExitCode | Should -Be 0
        $result.GateRan | Should -BeTrue
    }

    It 'GivenHookFile_WhenInspected_ThenRunsThisScript' {
        # Given
        $hook = Join-Path $PSScriptRoot '..\..\.githooks\pre-push'

        # When
        $content = Get-Content $hook -Raw

        # Then
        $content | Should -Match 'scripts/pre-push\.ps1'
    }
}
