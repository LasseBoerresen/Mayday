#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/review-pr.ps1 (ADR 0010, ADR 0014, ADR 0015, ADR 0026).
#
# Each review test gets a copy of a scratch git repository with one commit and runs the script through a wrapper
# script, in this session (ScriptTestSupport.ps1); one runs it in a child PowerShell, as the authoring session does.
# gh and claude are replaced with commands that append to a log, so nothing reaches GitHub or a model. Names follow
# the repo's Given/When/Then convention.

BeforeAll {
    $script:ReviewPr = Join-Path $PSScriptRoot '..\review-pr.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path
    . (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')

    # Runs a wrapper script and returns its exit code and combined output: in this session, or with -InProcess in a
    # child powershell.
    function Invoke-Wrapper([string] $Body, [switch] $InProcess) {
        $wrapper = Join-Path $TestDrive "wrapper-$([guid]::NewGuid().ToString('N')).ps1"
        Set-Content -Path $wrapper -Value $Body
        if (-not $InProcess) { return Invoke-InSession $wrapper }
        $ErrorActionPreference = 'Continue'
        $output = '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper 2>&1 | ForEach-Object { "$_" } | Out-String
        [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    }

    # Runs review-pr.ps1 against $script:Repo. The script block bodies stand in for gh and claude; LOG is replaced by
    # the log path and SHA by the scratch repository's head commit.
    function Invoke-ReviewPr(
        [string] $PullRequest = '[pscustomobject]@{ number = 7; headRefOid = ''SHA''; baseRefName = ''master''; isDraft = $false; state = ''OPEN'' }',
        [string] $Review = 'param($Prompt, $Directory) Add-Content -Path ''LOG'' -Value "review $(git -C $Directory rev-parse HEAD) reviewer=$env:MAYDAY_CLAUDE_REVIEWER"; Add-Content -Path ''LOG'' -Value "dir $Directory"; Set-Content -Path ''LOG.prompt'' -Value $Prompt; ''Looks fine.''',
        [switch] $Force,
        [switch] $InProcess) {
        $forceArg = if ($Force) { '-Force' } else { '' }
        $body = @"
& '$script:ReviewPr' -RepoRoot '$script:Repo' $forceArg ``
    -GetPullRequest { $PullRequest } ``
    -Review { $Review } ``
    -PostComment { param(`$Number, `$BodyFile) Add-Content -Path 'LOG' -Value "post `$Number `$(Get-Content `$BodyFile -Raw)" }
exit `$LASTEXITCODE
"@.Replace('LOG', $script:Log).Replace('SHA', $script:Sha)
        Invoke-Wrapper $body -InProcess:$InProcess
    }

    function Get-Log { if (Test-Path $script:Log) { @(Get-Content $script:Log) } else { @() } }
}

Describe 'review-pr.ps1' {
    BeforeAll {
        # Built once; each test works on a copy.
        $script:Fixture = Join-Path $TestDrive 'fixture'
        New-Item -ItemType Directory -Path $script:Fixture | Out-Null
        git -C $script:Fixture init -q
        Set-Content -Path (Join-Path $script:Fixture 'Code.cs') -Value 'class A {}'
        git -C $script:Fixture add . 2>$null
        git -C $script:Fixture -c user.name=t -c user.email=t@t commit -q -m init
        $script:FixtureSha = (git -C $script:Fixture rev-parse HEAD).Trim()
    }

    BeforeEach {
        $script:Repo = Copy-Fixture $script:Fixture (Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))")
        $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
        $script:Sha = $script:FixtureSha
    }

    It 'GivenOpenPullRequest_WhenRun_ThenReviewsItsHeadAndPostsTheReview' {
        # When: in its own process, as the authoring session runs it
        $result = Invoke-ReviewPr -InProcess

        # Then
        $result.ExitCode | Should -Be 0
        $log = Get-Log
        $log | Should -Contain "review $script:Sha reviewer=1"
        ($log -join "`n") | Should -Match "post 7 [\s\S]*$script:Sha[\s\S]*Looks fine\."
    }

    It 'GivenOpenPullRequest_WhenRun_ThenPrintsThePostedReview' {
        # Given: the authoring session runs the review in the background and reads it when the task ends

        # When
        $result = Invoke-ReviewPr

        # Then
        $result.Output | Should -Match "Claude review of $script:Sha[\s\S]*Looks fine\."
    }

    It 'GivenOpenPullRequest_WhenRun_ThenReviewsInASeparateCheckoutRemovedAfterwards' {
        # When
        Invoke-ReviewPr | Out-Null

        # Then
        $directory = (Get-Log | Where-Object { $_ -like 'dir *' }) -replace '^dir ', ''
        $directory | Should -Not -BeNullOrEmpty
        $directory | Should -Not -Be $script:Repo
        $directory | Should -Not -Exist
        (git -C $script:Repo worktree list | Measure-Object).Count | Should -Be 1
    }

    Context 'the prompt of one review' {
        BeforeAll {
            # One review, whose prompt every test here reads.
            $script:Repo = Copy-Fixture $script:Fixture (Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))")
            $script:Log = Join-Path $TestDrive "log-$([guid]::NewGuid().ToString('N')).txt"
            $script:Sha = $script:FixtureSha
            Invoke-ReviewPr | Out-Null
            $script:Prompt = Get-Content "$script:Log.prompt" -Raw
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptNamesThePullRequestAndTheRepositoryRules' {
            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match '#7'
            $prompt | Should -Match 'CLAUDE\.md'
            $prompt | Should -Match 'docs/adr'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptTreatsUnfoldedFixupsAsFoldBeforeMergeNotFormatViolations' {
            # Given: CLAUDE.md asks for review fixes as fixup!/amend! commits, folded only once the review is satisfied

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'fixup!'
            $prompt | Should -Match 'amend!'
            $prompt | Should -Match 'fold'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptFlagsBareNumbersOutsideTheUnitsBoundariesAndExceptions' {
            # Given: CLAUDE.md, Hard rules, Units allows plain numbers only at named boundaries and under two exceptions

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'bare numbers instead of UnitsNet types'
            $prompt | Should -Match 'UnitsNet types, outside the boundaries'
            $prompt | Should -Match 'hot path'
            $prompt | Should -Match 'quantity UnitsNet lacks'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptAsksForLinearReferencesAsTitledLinksLookedUpInLinear' {
            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'Linear issue or project'
            $prompt | Should -Match 'ID and title'
            $prompt | Should -Match 'look (it|them) up'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptLimitsLinearReadsToTheIssuesAndProjectsInvolved' {
            # Given: the Linear tools can read any entity, such as the owner's notifications, and the review is posted
            # as a comment (ADR 0027)

            # When: the review run in BeforeAll

            # Then
            $script:Prompt | Should -Match 'In Linear, read only issues and projects that the pull request or your review mentions'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptAsksForMajorOrMinorFindingsUnderAVerdictLine' {
            # Given: the authoring session fixes Major findings and stops at a review without any
            # (docs/designs/may-84-review-loop.md)

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'Major'
            $prompt | Should -Match 'Minor'
            $prompt | Should -Match ([regex]::Escape('**Verdict:** <n> Major, <m> Minor'))
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptChecksEachCommitBodyForVerification' {
            # Given: CLAUDE.md, Commits, asks every commit body except chore for a Verification field

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'Problem/Rationale/Impact/Verification bodies'
            $prompt | Should -Match 'missing Verification field is Minor'
            $prompt | Should -Match 'Verification field that names a test that does not exist or does not exercise the change is Major'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptChecksTheDescriptionAgainstClaudeMdPullRequests' {
            # Given: CLAUDE.md, Pull requests, sets the description's risk level and Test changes section (ADR 0015)

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'description with gh pr view 7\b'
            $prompt | Should -Match 'CLAUDE\.md, Pull requests'
            $prompt | Should -Match 'Major: a test weakened[^\r\n]*without a reason'
            $prompt | Should -Match 'Major: a test added, changed or weakened that the Test changes section does not list'
            $prompt | Should -Match 'Major: a risk level lower than[^\r\n]*or no risk level'
            $prompt | Should -Match 'Major: a Critical PR that also carries changes unrelated'
            $prompt | Should -Match 'Minor: a risk level higher than[^\r\n]*top block over 5 lines'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptGradesAMissingOrWrongDesignDiagramAsMinor' {
            # Given: a changed design is shown in before and after diagrams, and only a changed design is (ADR 0026)

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'Minor: a diagram that CLAUDE\.md, Pull requests, requires is missing, or a diagram contradicts the code'
            $prompt | Should -Match 'Do not ask for diagrams when the change needs none'
            $prompt | Should -Match 'nor for a "before" of a new design'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptAsksForARiskLineAfterTheVerdictLine' {
            # Given: the review comment shows the reviewer's own risk grade under its Verdict line (ADR 0015)

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match ([regex]::Escape('**Verdict:** <n> Major, <m> Minor') + '[\s\S]*' + [regex]::Escape('**Risk:** <level> (agrees | understated | overstated | missing)'))
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptAsksToReadTheVisionFiles' {
            # Given: three vision files say what every change works toward (ADR 0017)

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'read[^\r\n]*VISION\.md, Mayday/VISION\.md and Ellie/VISION\.md'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptGradesCheckableVisionDriftAsMajor' {
            # Given: only drift a reviewer can check in the diff is Major; a missing Vision line is Minor (ADR 0017)

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'CLAUDE\.md, Vision'
            $prompt | Should -Match 'Major: a change that contradicts a non-goal or a higher-ranked purpose'
            $prompt | Should -Match 'Major: a change that bypasses or duplicates a seam'
            $prompt | Should -Match 'a strategy planned in a vision file or an accepted Linear issue'
            $prompt | Should -Not -Match 'a README or an accepted Linear issue names'
            $prompt | Should -Match 'Major: a change that hard-codes a mechanism the vision says will be replaced'
            $prompt | Should -Match 'Major: a change to a VISION\.md together with any other file'
            $prompt | Should -Match 'Minor: a missing \*\*Vision:\*\* line'
            $prompt | Should -Match 'a link that will not resolve on master once the pull request merges'
            $prompt | Should -Match 'Vision drift:'
        }

        It 'GivenOpenPullRequest_WhenRun_ThenPromptExemptsAnAllowedSeamFromTheTooBigMajor' {
            # Given: the seam rule in CLAUDE.md, Vision, allows a seam the task does not strictly need (ADR 0017)

            # When: the review run in BeforeAll

            # Then
            $prompt = $script:Prompt
            $prompt | Should -Match 'a solution clearly bigger than the issue needs \(a seam the seam rule in CLAUDE\.md, Vision, allows is not\)'
        }
    }

    It 'GivenHeadAlreadyReviewed_WhenRunAgain_ThenSkips' {
        # Given
        Invoke-ReviewPr | Out-Null

        # When
        $result = Invoke-ReviewPr

        # Then
        $result.ExitCode | Should -Be 0
        @(Get-Log | Where-Object { $_ -like 'review *' }).Count | Should -Be 1
    }

    It 'GivenHeadAlreadyReviewed_WhenForced_ThenReviewsAgain' {
        # Given
        Invoke-ReviewPr | Out-Null

        # When
        Invoke-ReviewPr -Force | Out-Null

        # Then
        @(Get-Log | Where-Object { $_ -like 'review *' }).Count | Should -Be 2
    }

    It 'GivenNewHeadWithTheCodeOfAReviewedHead_WhenRun_ThenSaysSoWithoutReviewing' {
        # Given: a fold of fixup commits gives a new head commit with unchanged code
        Invoke-ReviewPr | Out-Null
        $reviewed = $script:Sha
        git -C $script:Repo -c user.name=t -c user.email=t@t commit -q --allow-empty -m folded
        $script:Sha = (git -C $script:Repo rev-parse HEAD).Trim()

        # When
        $result = Invoke-ReviewPr

        # Then
        $result.ExitCode | Should -Be 0
        @(Get-Log | Where-Object { $_ -like 'review *' }).Count | Should -Be 1
        $result.Output | Should -Match "same code as the reviewed $reviewed"
    }

    It 'GivenNewHeadWithChangedCode_WhenRun_ThenReviewsIt' {
        # Given
        Invoke-ReviewPr | Out-Null
        Set-Content -Path (Join-Path $script:Repo 'Code.cs') -Value 'class B {}'
        git -C $script:Repo -c user.name=t -c user.email=t@t commit -q -am changed
        $script:Sha = (git -C $script:Repo rev-parse HEAD).Trim()

        # When
        Invoke-ReviewPr | Out-Null

        # Then
        Get-Log | Should -Contain "review $script:Sha reviewer=1"
    }

    It 'GivenDraftPullRequest_WhenRun_ThenSkips' {
        # When
        $result = Invoke-ReviewPr -PullRequest "[pscustomobject]@{ number = 7; headRefOid = 'SHA'; baseRefName = 'master'; isDraft = `$true; state = 'OPEN' }"

        # Then
        $result.ExitCode | Should -Be 0
        Get-Log | Should -BeNullOrEmpty
    }

    It 'GivenNoPullRequest_WhenRun_ThenSkips' {
        # When
        $result = Invoke-ReviewPr -PullRequest '$null'

        # Then
        $result.ExitCode | Should -Be 0
        Get-Log | Should -BeNullOrEmpty
    }

    It 'GivenReviewProducesNothing_WhenRun_ThenFailsWithoutPostingAndReviewsAgainNextTime' {
        # Given
        $failed = Invoke-ReviewPr -Review 'param($Prompt, $Directory) Add-Content -Path ''LOG'' -Value review; $global:LASTEXITCODE = 1'

        # When
        $result = Invoke-ReviewPr

        # Then
        $failed.ExitCode | Should -Be 1
        $result.ExitCode | Should -Be 0
        $log = Get-Log
        @($log | Where-Object { $_ -like 'review*' }).Count | Should -Be 2
        @($log | Where-Object { $_ -like 'post *' }).Count | Should -Be 1
    }
}

Describe 'claude review wiring' {
    It 'GivenSettings_WhenHooksRead_ThenNoneStartsAReview' {
        # Given: the authoring session starts the review once its push has finished (ADR 0014); a hook fires when a
        # background push starts, before the pull request has the new head

        # When
        $hooks = (Get-Content (Join-Path $script:RepoRoot '.claude\settings.json') -Raw | ConvertFrom-Json).hooks
        $commands = @($hooks.PSObject.Properties.Value | ForEach-Object { $_.hooks.command })

        # Then
        $commands | Should -Not -BeNullOrEmpty
        $commands | Where-Object { $_ -match 'review' } | Should -BeNullOrEmpty
    }

    It 'GivenDefaultReviewCommand_WhenInspected_ThenAllowsReadingLinearButNothingThatWrites' {
        # Given: CLAUDE.md asks for Linear issues and projects as links with ID and title taken from Linear, and the
        # review is posted as a comment, so the reviewer must be able to look them up, and only that
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($script:ReviewPr, [ref]$null, [ref]$null)
        $review = $ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'Review' }

        # When
        # Every mention of the connector, including a server-wide rule (mcp__claude_ai_Linear) or a wildcard, which would
        # grant its write tools too
        $linear = @([regex]::Matches($review.DefaultValue.Extent.Text, 'mcp__claude_ai_Linear[\w*]*') | ForEach-Object { $_.Value })

        # Then: exactly these two read tools
        ($linear | Sort-Object) | Should -Be @(
            'mcp__claude_ai_Linear__RetrieveEntities', 'mcp__claude_ai_Linear__SearchEntities')
    }

    It 'GivenWorkflows_WhenListed_ThenNoneReviewsPullRequestsOnGitHub' {
        Join-Path $script:RepoRoot '.github\workflows\claude-review.yml' | Should -Not -Exist
    }
}
