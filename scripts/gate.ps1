<#
.SYNOPSIS
    Runs the local quality gate: build the solution, then run the blocking test set.

.DESCRIPTION
    The same checks as the optional GitHub workflow (.github/workflows/ci.yml): a build and the tests that are
    not marked [Quarantine]; plus the Pester tests of these scripts. Exits non-zero when any step fails.

    A pass is remembered per configuration, and apart for -Physical and for -CoverageMode Enforce, against a
    fingerprint of the working tree (every non-Markdown file git tracks or could track). When the tree is unchanged since the last pass the gate returns immediately, so
    it can run on every Claude Code stop and every push without repeating work. Use -Force to ignore the memory.

    Without -Physical (the turn-end gate) it leaves out script tests that cannot have changed their outcome: when only C#
    outside scripts and quality-gates, and documentation, changed since all script tests last passed in this worktree,
    it runs only the script test files that read the repository's C# or documentation (ADR 0024). With -Physical or
    -Force it always runs them all.

    Without -Physical the gate never drives the robot: the tests marked Tier=Physical or Tier=Manual are excluded,
    because user secrets can say the robot is clear to move and override the environment.
    MAYDAY_ROBOT_IS_CLEAR_TO_MOVE is also forced to False, so a physical test that lacks the trait still skips. This is
    the Claude Code Stop hook's gate.

    With -Physical (the pre-push gate) it runs every test except Tier=Manual against the robot. It first fails
    when the committed branch quarantines or skips a test that exists on origin/master (scripts/quarantine-ratchet.ps1),
    even when the working tree already passed. It then fails unless the operator has said the robot is clear to move
    (MAYDAY_ROBOT_IS_CLEAR_TO_MOVE is True, read like the tests read it) and the robot is connected (its serial adapter
    is present and its port opens). After building, it fails when listing the physical tests fails or lists none that
    is not quarantined. Then it runs the
    hardware-free tests, the quarantined hardware-free tests and every physical test method in a process of its own,
    so a test that leaves the robot's port open cannot fail the next one. The connected check and the physical test
    runs each hold the robot lock (scripts/robot-lock.ps1), shared by every worktree: while another session holds it,
    the gate waits, saying who holds it, and fails after -RobotLockTimeout. It fails when a test that is not quarantined
    fails, when any test is skipped, when a physical method run executes no test, and when a quarantined test passes:
    its [Quarantine] must then be removed. It
    reports every such test before failing. Mayday/Mayday and EllieMain are never run; manual tests are run by hand.
    The runs that are not quarantined collect C# coverage with coverage.runsettings. After the script tests the gate
    reports that coverage (covered and coverable lines per production project, from the hardware-free runs and from all
    of them) and checks the coverage ratchet against the merge-base with origin/master (ADR 0018): every changed line
    covered, no covered line dropped. -CoverageMode says whether a violation fails the gate. A report that cannot be
    produced fails it in either mode. A physical pass is remembered with the merge-base, so a new merge-base reruns it.

    The tests run per test project, in the order -TestProjects lists them. Every project runs even when an earlier one
    fails; the step then fails and names the projects that failed.

.PARAMETER Configuration
    Build configuration. Release matches CI; Debug is faster for tight loops.

.PARAMETER Quarantined
    Also run the hardware-free [Quarantine] tests, non-blocking, and report any that now pass. Physical and manual
    ones are left out; -Physical runs the quarantined physical tests itself.

.PARAMETER Physical
    Run the physical tier against the robot as described above. A physical pass is remembered apart from a
    hardware-free one.

.PARAMETER Force
    Run even when the working tree matches the last passing run.

.PARAMETER RepoRoot
    The git working tree to gate. Defaults to the repository this script lives in; the script tests point it at a
    scratch repository.

.PARAMETER BuildCommand
    Runs the build; receives the configuration. Must leave a non-zero $LASTEXITCODE on failure. Defaults to
    building Mayday.sln. Overridden by the script tests so they do not compile the solution.

.PARAMETER TestProjects
    The test projects the gate runs, as paths relative to the repository root. Defaults to $GatedTestProjects in
    scripts/test-projects.ps1. The script tests replace it with fake project names.

.PARAMETER TestCommand
    Receives a test project, the configuration and a results file path and runs that project's blocking tests, with the
    same contract as -BuildCommand. Defaults to the project's tests without the [Quarantine], physical and manual ones,
    with their results written there as TRX, which the gate reads the slow tests' times from.

.PARAMETER ScriptTestCommand
    Runs the tests of the scripts themselves; receives the configuration and the folders or files of the script tests to
    run, with the same contract as -BuildCommand. Defaults to running them with Pester in parallel processes, by
    scripts/pester-parallel.ps1. The script tests replace it with a no-op so the gate does not run itself recursively.

.PARAMETER RatchetCommand
    With -Physical: receives the repository root and checks the quarantine ratchet, with the same contract as
    -BuildCommand. Defaults to scripts/quarantine-ratchet.ps1 against origin/master.

.PARAMETER ClearToMoveCommand
    With -Physical: receives the repository root and returns the value of MAYDAY_ROBOT_IS_CLEAR_TO_MOVE. Defaults to
    TestSupport's user secrets, falling back to the environment, the precedence the tests use.

.PARAMETER ConnectedCommand
    With -Physical: checks that the robot is connected, leaving a non-zero $LASTEXITCODE when it is not. Defaults to
    finding Mayday's FTDI serial adapter and opening its port.

.PARAMETER ListTestsCommand
    With -Physical: receives a test project, the configuration and a test filter and returns the fully qualified
    names of the project's matching tests. Defaults to dotnet test --list-tests on that project. The gate runs it for
    every project at the same time, each in a runspace of its own, so it must not use the caller's variables.

.PARAMETER TestRunCommand
    With -Physical: receives a test project, the configuration, a test filter, a results file path and whether to
    collect coverage, runs the project's matching tests and writes their results there as TRX. Each run's results file
    lies in a folder of its own, which the run may also write other results into. Defaults to dotnet test on that
    project, with coverlet writing its report into that folder through coverage.runsettings when asked to collect
    coverage.

.PARAMETER CoverageMode
    With -Physical: Report (the default) prints the coverage ratchet's violations without failing on them; Enforce fails
    the gate on any.

.PARAMETER RobotLockTimeout
    With -Physical: how long the gate waits for the robot lock, at the connected check and again before the physical
    test runs, before it fails naming the holder. Defaults to 15 minutes.

.PARAMETER CoverageCommand
    With -Physical: receives the repository root, the results folder, the test runs (each with its Name, Project,
    Physical, Quarantined and results Folder), the coverage mode and the configuration, and reports and checks the
    coverage the runs collected. Fails, by throwing or with the same contract as -BuildCommand, when the report cannot be
    produced or, in Enforce mode, on a violation. Defaults to Invoke-CoverageCheck in scripts/coverage.ps1.
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release',
    [switch] $Quarantined,
    [switch] $Physical,
    [switch] $Force,
    [ValidateSet('Report', 'Enforce')]
    [string] $CoverageMode = 'Report',
    [string] $RepoRoot,
    [string[]] $TestProjects,
    [TimeSpan] $RobotLockTimeout = [TimeSpan]::FromMinutes(15),
    [scriptblock] $BuildCommand = {
        param($Configuration)
        dotnet build Mayday.sln --configuration $Configuration --nologo --verbosity quiet
    },
    [scriptblock] $TestCommand = {
        param($Project, $Configuration, $ResultsFile)
        dotnet test $Project --configuration $Configuration --no-build --nologo `
            --filter 'Quarantine!=true&Tier!=Physical&Tier!=Manual' `
            --logger "trx;LogFileName=$(Split-Path -Leaf $ResultsFile)" --results-directory (Split-Path $ResultsFile)
    },
    [scriptblock] $ScriptTestCommand = {
        param($Configuration, $Paths)
        & './scripts/pester-parallel.ps1' -Path $Paths -TestTimesPath $pesterTimesPath
    },
    [scriptblock] $RatchetCommand = {
        param($RepoRoot)
        & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $RepoRoot 'scripts/quarantine-ratchet.ps1') `
            -RepoRoot $RepoRoot -Upstream origin/master
    },
    [scriptblock] $ClearToMoveCommand = {
        param($RepoRoot)
        # TestConfiguration adds the environment first and the user secrets second, so a secret wins.
        $value = $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE
        $secretsId = Select-String -Path (Join-Path $RepoRoot 'TestSupport/TestSupport.csproj') -Pattern '<UserSecretsId>([^<]+)<' |
            ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -First 1
        $secrets = Join-Path $env:APPDATA "Microsoft/UserSecrets/$secretsId/secrets.json"
        # Read by pattern, not ConvertFrom-Json: the configuration reader accepts trailing commas, and so must this.
        if ($secretsId -and (Test-Path $secrets)) {
            $match = Select-String -Path $secrets -Pattern '"MAYDAY_ROBOT_IS_CLEAR_TO_MOVE"\s*:\s*"?([^",\s}]+)'
            if ($match) {
                $raw = $match.Matches[0].Groups[1].Value
                # A JSON true reaches the tests as "True".
                $value = if ($raw -eq 'true') { 'True' } elseif ($raw -eq 'false') { 'False' } else { $raw }
            }
        }
        $value
    },
    [scriptblock] $ConnectedCommand = {
        $portName = Get-RobotAdapterPort
        if (-not $portName) {
            Write-Host "Robot not connected: no FTDI serial adapter with serial number $RobotAdapterSerialNumber is present."
            $global:LASTEXITCODE = 1
            return
        }
        $port = New-Object System.IO.Ports.SerialPort $portName
        try {
            $port.Open()
            $global:LASTEXITCODE = 0
        }
        catch {
            Write-Host "Robot not connected: port $portName of adapter $RobotAdapterSerialNumber does not open: $($_.Exception.Message)"
            $global:LASTEXITCODE = 1
        }
        finally { $port.Dispose() }
    },
    [scriptblock] $ListTestsCommand = {
        param($Project, $Configuration, $Filter)
        # dotnet test lists one test per line, indented by four spaces, after a header.
        dotnet test $Project --configuration $Configuration --no-build --nologo --list-tests --filter $Filter |
            Where-Object { $_ -match '^    \S' } | ForEach-Object { $_.Trim() }
    },
    [scriptblock] $TestRunCommand = {
        param($Project, $Configuration, $Filter, $ResultsFile, $Coverage)
        # The one runsettings file, passed here so that no test project can collect differently (ADR 0018).
        $coverageArgs = if ($Coverage) { '--settings', 'coverage.runsettings', '--collect', 'XPlat Code Coverage' } else { @() }
        dotnet test $Project --configuration $Configuration --no-build --nologo --filter $Filter @coverageArgs `
            --logger "trx;LogFileName=$(Split-Path -Leaf $ResultsFile)" --results-directory (Split-Path $ResultsFile)
    },
    [scriptblock] $CoverageCommand = {
        param($RepoRoot, $ResultsDir, $Runs, $Mode, $Configuration)
        . (Join-Path $RepoRoot 'scripts/coverage.ps1')
        Invoke-CoverageCheck -RepoRoot $RepoRoot -ResultsDir $ResultsDir -Runs $Runs -Mode $Mode -Configuration $Configuration
    }
)

$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
# Read here, not as the parameter's default: Windows PowerShell leaves $PSScriptRoot empty there.
if (-not $PSBoundParameters.ContainsKey('TestProjects')) {
    . (Join-Path $PSScriptRoot 'test-projects.ps1')
    $TestProjects = $GatedTestProjects
}
. (Join-Path $PSScriptRoot 'test-timings.ps1')
. (Join-Path $PSScriptRoot 'robot-lock.ps1')
. (Join-Path $PSScriptRoot 'robot-adapter.ps1')
Set-Location $RepoRoot

# git runs hooks of a linked worktree with GIT_DIR (and for some hooks GIT_INDEX_FILE) set to absolute paths. Left
# in place they override the repository found from $RepoRoot, here and in every step: the script tests' scratch
# `git init` would then reinitialize the real repository as bare. The gate finds its repository from $RepoRoot only.
'GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_COMMON_DIR', 'GIT_PREFIX', 'GIT_OBJECT_DIRECTORY',
    'GIT_ALTERNATE_OBJECT_DIRECTORIES' | ForEach-Object { Remove-Item -Path "Env:$_" -ErrorAction SilentlyContinue }

if (-not $Physical) { $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = 'False' }

# "path hash" for every file whose content the gate's outcome depends on.
function Get-TreeFiles {
    $files = git ls-files --cached --others --exclude-standard |
        # .claude/ counts: its settings hold the hooks, so pre-push treats it as code too.
        Where-Object { $_ -notmatch '\.md$' -and $_ -notmatch '^(\.idea|knowledge|docs|Media)/' } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Sort-Object
    foreach ($file in $files) { "$file $((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash)" }
}

function Get-Fingerprint([string[]] $TreeFiles) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($TreeFiles -join "`n"))
    [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes))
}

# Every script test, and those a change of the robots' C# or of documentation can break, because they read the
# repository's own: Wiring its C#, TestProjects its CLAUDE.md files. A new script test that reads either belongs here.
$AllScriptTests = 'scripts/Tests', 'quality-gates/Tests'
$ScriptTestsReadingSources = 'quality-gates/Tests/Wiring.Tests.ps1', 'scripts/Tests/TestProjects.Tests.ps1'

function Invoke-Step([string] $Name, [scriptblock] $Command) {
    Write-Host "== $Name"
    $global:LASTEXITCODE = 0
    $watch = [Diagnostics.Stopwatch]::StartNew()
    & $Command
    $exitCode = $LASTEXITCODE
    $script:Timings += [pscustomobject]@{ Kind = 'step'; Name = $Name; Seconds = $watch.Elapsed.TotalSeconds; Passed = $exitCode -eq 0 }
    if ($exitCode -ne 0) {
        Write-Host "== FAILED: $Name (exit $exitCode)"
        Save-Timings
        exit $exitCode
    }
}

# Records this run's step, project and slow test times in the shared history and rewrites the dashboard (MAY-163).
# Timing is a report: a failure here is printed and never fails the gate.
function Save-Timings {
    try {
        # The turn-end gate's folder, or the pre-push gate's run-<i> folders (not the merge-base's baseline runs).
        $resultsFiles = @(
            if ($Physical) {
                Get-ChildItem -Path $resultsDir -Directory -Filter 'run-*' -ErrorAction SilentlyContinue |
                    Get-ChildItem -Filter *.trx
            }
            else { Get-ChildItem -Path $turnEndResultsDir -Filter *.trx -ErrorAction SilentlyContinue }
            Get-Item -LiteralPath $pesterTimesPath -ErrorAction SilentlyContinue
        ) | Where-Object { $_.LastWriteTimeUtc -ge $gateStart } # A gate that fails early still has an earlier run's.
        $tests = @($resultsFiles | ForEach-Object {
                if ($_.Extension -eq '.trx') { Read-TrxSlowTests $_.FullName } else { Read-PesterSlowTests $_.FullName }
            })
        $dir = Get-TimingDir $RepoRoot
        Add-TimingRecords -Dir $dir -RunId (Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff') -Gate $gateName `
            -Configuration $Configuration -Records (@($script:Timings) + $tests)
        $dashboard = Write-TimingDashboard -Dir $dir
        Write-Host "   Test times: $dashboard"
    }
    catch { Write-Host "   Test times not recorded: $($_.Exception.Message)" }
}

# Runs a command once per test project, every project even after one fails, and fails naming the projects that
# failed, with the exit code of the first.
function Invoke-PerProject([scriptblock] $Command) {
    $failed = @()
    $exitCode = 0
    foreach ($project in $TestProjects) {
        Write-Host "-- $project"
        $global:LASTEXITCODE = 0
        $watch = [Diagnostics.Stopwatch]::StartNew()
        & $Command $project | Out-Host
        $script:Timings += [pscustomobject]@{
            Kind = 'project'; Name = [IO.Path]::GetFileNameWithoutExtension($project); Seconds = $watch.Elapsed.TotalSeconds
            Passed = $LASTEXITCODE -eq 0
        }
        if ($LASTEXITCODE -ne 0) {
            if (-not $failed) { $exitCode = $LASTEXITCODE }
            $failed += $project
        }
    }
    if ($failed) { Write-Host "Failed in: $($failed -join ', ')" }
    $global:LASTEXITCODE = $exitCode
}

# The test runs of the physical tier: each test project's hardware-free tests and quarantined ones, then each physical
# test method in its own process, with the project that lists it. One process per method because a physical test that
# leaves the robot's port open makes every later one in the same process fail (MAY-81).
function Get-PhysicalTierRuns {
    foreach ($project in $TestProjects) {
        [pscustomobject]@{ Name = "Hardware-free tests in $project"; Project = $project; Filter = 'Quarantine!=true&Tier!=Physical&Tier!=Manual'; Physical = $false; Quarantined = $false; MustRun = $false }
        [pscustomobject]@{ Name = "Quarantined hardware-free tests in $project"; Project = $project; Filter = 'Quarantine=true&Tier!=Physical&Tier!=Manual'; Physical = $false; Quarantined = $true; MustRun = $false }
    }
    foreach ($quarantined in $false, $true) {
        foreach ($listed in $script:PhysicalMethods[$quarantined]) {
            $method = $listed.Method
            $name = if ($quarantined) { "Quarantined physical test $method" } else { "Physical test $method" }
            # A listed method must run: a filter that matches nothing would otherwise pass without the robot moving.
            [pscustomobject]@{ Name = $name; Project = $listed.Project; Filter = "FullyQualifiedName=$method"; Physical = $true; Quarantined = $quarantined; MustRun = $true }
        }
    }
}

# Runs $ListTestsCommand for every listing (Project, Filter) at the same time, because each takes seconds and they need
# nothing from each other, and returns each listing's Tests and ExitCode, in the order given.
function Invoke-Listings([object[]] $Listings) {
    $list = {
        param($Command, $RepoRoot, $Project, $Configuration, $Filter)
        Set-Location $RepoRoot
        $global:LASTEXITCODE = 0
        $tests = @(& ([scriptblock]::Create($Command)) $Project $Configuration $Filter)
        [pscustomobject]@{ Tests = $tests; ExitCode = $global:LASTEXITCODE }
    }
    $pool = [runspacefactory]::CreateRunspacePool(1, $Listings.Count)
    $pool.Open()
    try {
        $running = foreach ($listing in $Listings) {
            $shell = [powershell]::Create()
            $shell.RunspacePool = $pool
            [void] $shell.AddScript($list.ToString()).AddArgument($ListTestsCommand.ToString()).AddArgument($RepoRoot).
                AddArgument($listing.Project).AddArgument($Configuration).AddArgument($listing.Filter)
            [pscustomobject]@{ Shell = $shell; Handle = $shell.BeginInvoke() }
        }
        foreach ($run in $running) {
            # A listing that throws must fail the gate, not pass for one without tests.
            try { $run.Shell.EndInvoke($run.Handle) | Select-Object -Last 1 }
            catch { [pscustomobject]@{ Tests = @("$($_.Exception.Message)"); ExitCode = 1 } }
            finally { $run.Shell.Dispose() }
        }
    }
    finally { $pool.Dispose() }
}

# The physical test methods of every test project, each with its project, by whether they are quarantined, in
# $script:PhysicalMethods. Fails when listing fails or lists no physical test that is not quarantined in any project:
# a gate that ran no physical test must not record a physical pass.
function Read-PhysicalMethods {
    $script:PhysicalMethods = @{ $false = @(); $true = @() }
    $listings = @(foreach ($quarantined in $false, $true) {
            $filter = 'Tier=Physical&Quarantine' + $(if ($quarantined) { '=' } else { '!=' }) + 'true'
            foreach ($project in $TestProjects) {
                [pscustomobject]@{ Project = $project; Filter = $filter; Quarantined = $quarantined }
            }
        })
    $results = @(Invoke-Listings $listings)
    for ($i = 0; $i -lt $listings.Count; $i++) {
        $listing = $listings[$i]
        if ($results[$i].ExitCode -ne 0) {
            Write-Host "Listing the tests matching '$($listing.Filter)' in $($listing.Project) failed (exit $($results[$i].ExitCode))."
            $results[$i].Tests | ForEach-Object { Write-Host "  $_" }
            $global:LASTEXITCODE = $results[$i].ExitCode
            return
        }
        # A theory may be listed once per case; its cases run together, by method.
        $script:PhysicalMethods[$listing.Quarantined] += @($results[$i].Tests | ForEach-Object { ($_ -split '\(')[0] } |
                Sort-Object -Unique | ForEach-Object { [pscustomobject]@{ Project = $listing.Project; Method = $_ } })
    }
    $global:LASTEXITCODE = 0
    if ($script:PhysicalMethods[$false].Count -eq 0) {
        Write-Host 'No physical test is listed: the gate would pass without moving the robot.'
        $global:LASTEXITCODE = 1
    }
}

# What a test run's results break: a failing or skipped test, in a quarantined run a test that passes, and in a run
# that must run a test, no test at all.
function Get-RunProblems($Run, [string] $ResultsFile, [int] $ExitCode) {
    if (-not (Test-Path $ResultsFile)) {
        if ($ExitCode -ne 0) { "$($Run.Name): no results (exit $ExitCode)" }
        elseif ($Run.MustRun) { "$($Run.Name): no test executed" }
        return
    }
    $results = @(([xml](Get-Content -Path $ResultsFile -Raw)).TestRun.Results.UnitTestResult | Where-Object { $_ })
    if ($Run.MustRun -and $results.Count -eq 0) { "$($Run.Name): no test executed" }
    $byMethod = $results | Group-Object { ($_.testName -split '\(')[0] }
    foreach ($method in $byMethod) {
        $outcomes = @($method.Group | ForEach-Object { $_.outcome })
        if ($outcomes -contains 'NotExecuted') { "SKIPPED $($method.Name)" }
        elseif ($Run.Quarantined -and -not ($outcomes | Where-Object { $_ -ne 'Passed' })) {
            "PASSES WHILE QUARANTINED $($method.Name): remove its [Quarantine]"
        }
        elseif (-not $Run.Quarantined -and ($outcomes | Where-Object { $_ -ne 'Passed' })) { "FAILED $($method.Name)" }
    }
    if (-not $Run.Quarantined -and $ExitCode -ne 0 -and -not ($results | Where-Object { $_.outcome -ne 'Passed' })) {
        "$($Run.Name): exit $ExitCode with no failing test reported"
    }
}

$gitDir = git rev-parse --absolute-git-dir
$resultsDir = Join-Path $gitDir 'gate-results'
# Apart from the pre-push gate's results, which the turn-end gate must not delete: they hold its coverage report.
$turnEndResultsDir = Join-Path $resultsDir 'turn-end'
# An Enforce pass is remembered apart: a Report pass let coverage violations through, so it must not satisfy Enforce.
$memory = Join-Path $gitDir ("gate-passed-$Configuration" + $(if ($Physical) { '-Physical' } else { '' }) +
    $(if ($CoverageMode -eq 'Enforce') { '-Enforce' } else { '' }))
$treeFiles = @(Get-TreeFiles)
$fingerprint = Get-Fingerprint $treeFiles
# What the script tests depend on, apart from those in $ScriptTestsReadingSources: every file but the robots' C#.
# Remembered once for every configuration, because the script tests do not depend on it.
$scriptTestMemory = Join-Path $gitDir 'script-tests-passed'
$scriptTestFingerprint = Get-Fingerprint @($treeFiles | Where-Object { $_ -notmatch '\.cs [0-9A-F]+$' -or $_ -match '^(scripts|quality-gates)/' })
$gateName = Get-GateName $Physical
$script:Timings = @()
$gateStart = [DateTime]::UtcNow
$pesterTimesPath = Join-Path $resultsDir 'pester-times.json'
if ($Physical) {
    # The coverage ratchet compares with the merge-base, which the working tree fingerprint does not see: once
    # origin/master moves, the same tree must be checked again.
    $mergeBase = & { $ErrorActionPreference = 'Continue'; git merge-base HEAD origin/master 2>$null }
    $fingerprint = "$fingerprint merge-base $mergeBase".TrimEnd()
}

# Before the remembered pass: the ratchet reads commits, which the working tree fingerprint does not see, so committing
# a quarantine after a pass would otherwise skip it.
if ($Physical) { Invoke-Step 'Quarantine ratchet' { & $RatchetCommand $RepoRoot } }

if (-not $Force -and (Test-Path $memory) -and ((Get-Content $memory -Raw).Trim() -eq $fingerprint)) {
    Write-Host "== The $gateName ($Configuration) already passed for this exact working tree; skipping. Use -Force to rerun."
    exit 0
}

if ($Physical) {
    Invoke-Step 'Robot clear to move' {
        $clearToMove = & $ClearToMoveCommand $RepoRoot
        if ($clearToMove -cne 'True') {
            Write-Host ("MAYDAY_ROBOT_IS_CLEAR_TO_MOVE is '$clearToMove', not 'True', in the TestSupport user secrets or the " +
                'environment. Set it to True yourself once Mayday is placed safely and may move.')
            $global:LASTEXITCODE = 1
        }
    }
    Invoke-Step 'Robot connected' {
        # The check opens the robot's port, which fails while another session drives the robot: wait for it instead.
        try { $lock = Enter-RobotLock -Purpose 'gate: robot connected check' -RepoRoot $RepoRoot -Timeout $RobotLockTimeout }
        catch { Write-Host $_.Exception.Message; $global:LASTEXITCODE = 1; return }
        try { & $ConnectedCommand } finally { Exit-RobotLock $lock }
    }
}

Invoke-Step "Build ($Configuration)" { & $BuildCommand $Configuration }

if ($Physical) {
    Invoke-Step "List physical tests ($Configuration)" {
        $ErrorActionPreference = 'Continue'
        Read-PhysicalMethods
    }
    Invoke-Step "Tests with the robot, manual excluded ($Configuration)" {
        # A failing test writes to stderr. With redirected streams, Windows PowerShell turns such a line into an error
        # record, which the Stop preference would make terminating; the exit codes and TRX files report the outcome.
        $ErrorActionPreference = 'Continue'
        Remove-Item -Recurse -Force -Path $resultsDir -ErrorAction SilentlyContinue
        $script:Runs = @(Get-PhysicalTierRuns)
        $runAt = {
            param($i)
            $run = $script:Runs[$i]
            Write-Host "-- $($run.Name)"
            # A folder per run, so whatever else a run writes there stays apart from the other runs' results.
            $resultsFile = Join-Path $resultsDir "run-$i/$([IO.Path]::GetFileNameWithoutExtension($run.Project))-run-$i.trx"
            $run | Add-Member -NotePropertyName Folder -NotePropertyValue (Split-Path $resultsFile)
            $global:LASTEXITCODE = 0
            # Quarantined runs fail by design, so their coverage is never used.
            & $TestRunCommand $run.Project $Configuration $run.Filter $resultsFile (-not $run.Quarantined) | Out-Host
            Get-RunProblems $run $resultsFile $LASTEXITCODE
        }
        $indices = @(0..($script:Runs.Count - 1))
        $problems = @(foreach ($i in $indices) { if (-not $script:Runs[$i].Physical) { & $runAt $i } })
        # Only the physical runs, which come last, hold the robot lock: the hardware-free runs take minutes and need
        # no robot, so another session can use it meanwhile.
        $physicalIndices = @($indices | Where-Object { $script:Runs[$_].Physical })
        $lock = $null
        try { $lock = Enter-RobotLock -Purpose "gate: $($physicalIndices.Count) physical test runs" -RepoRoot $RepoRoot -Timeout $RobotLockTimeout }
        catch { $problems += "Physical tests not run: $($_.Exception.Message)" }
        if ($lock) {
            try { $problems += @(foreach ($i in $physicalIndices) { & $runAt $i }) } finally { Exit-RobotLock $lock }
        }
        if ($problems) {
            Write-Host 'Problems:'
            $problems | ForEach-Object { Write-Host "  $_" }
            $global:LASTEXITCODE = 1
        }
        else { $global:LASTEXITCODE = 0 }
    }
}
else {
    Invoke-Step "Tests, quarantined excluded ($Configuration)" {
        Remove-Item -Recurse -Force -Path $turnEndResultsDir -ErrorAction SilentlyContinue
        Invoke-PerProject {
            param($Project)
            $resultsFile = Join-Path $turnEndResultsDir "$([IO.Path]::GetFileNameWithoutExtension($Project)).trx"
            & $TestCommand $Project $Configuration $resultsFile
        }
    }
}

if (-not $Physical -and -not $Force -and (Test-Path $scriptTestMemory) -and
    ((Get-Content $scriptTestMemory -Raw).Trim() -eq $scriptTestFingerprint)) {
    # A step name of its own, so the dashboard's line for all script tests is not drawn from a few of them.
    Invoke-Step 'Script tests that read the sources (Pester)' {
        Write-Host '   Only C# and documentation changed since the script tests last passed; the pre-push gate runs them all.'
        & $ScriptTestCommand $Configuration $ScriptTestsReadingSources
    }
}
else {
    Invoke-Step 'Script tests (Pester)' { & $ScriptTestCommand $Configuration $AllScriptTests }
    Set-Content -Path $scriptTestMemory -Value $scriptTestFingerprint -NoNewline
}

if ($Physical) {
    # Last, so the gate's output ends with the coverage summary (ADR 0018).
    $coverageTitle = if ($CoverageMode -eq 'Enforce') { "Coverage ratchet, enforcing ($Configuration)" } else { "Coverage report ($Configuration)" }
    Invoke-Step $coverageTitle {
        try { & $CoverageCommand $RepoRoot $resultsDir $script:Runs $CoverageMode $Configuration }
        catch {
            Write-Host "The coverage report could not be produced: $($_.Exception.Message)"
            $global:LASTEXITCODE = 1
        }
    }
}

if ($Quarantined) {
    Write-Host '== Quarantined tests (expected to fail, non-blocking)'
    # Hardware-free only: in one process a physical test would drive the robot outside the one-process-per-method runs,
    # and manual tests are run by hand.
    foreach ($project in $TestProjects) {
        Write-Host "-- $project"
        dotnet test $project --configuration $Configuration --no-build --nologo `
            --filter 'Quarantine=true&Tier!=Physical&Tier!=Manual' |
            Select-String -Pattern 'Passed!|Failed!|Passed |Total tests|Passed:|Failed:'
    }
    Write-Host '   Any quarantined test that passes should lose its [Quarantine] attribute.'
    $global:LASTEXITCODE = 0
}

Set-Content -Path $memory -Value $fingerprint -NoNewline
Save-Timings
Write-Host "== The $gateName ($Configuration) passed."
exit 0
