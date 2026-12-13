<#
.SYNOPSIS
    Checks the exit condition for enforcing the coverage ratchet: hardware-free coverage stays the same over many runs.

.DESCRIPTION
    Run by hand, never by a hook (ADR 0018). Builds once, then runs every gated test project's hardware-free tests that
    are not quarantined, with coverage, -Runs times, each run into a folder of its own. It never drives the robot: the
    filter leaves out Tier=Physical and Tier=Manual, and MAYDAY_ROBOT_IS_CLEAR_TO_MOVE is set to False as a fallback.

    It then prints every line that was covered in some runs and not in others, or coverable in some runs only, the
    number of runs in which the real-clock cadence test passed, and every other failing test. It exits 0 only when no
    line flipped, the cadence test passed in every run and no test failed; enforcing starts once 25 runs in a row do.

.PARAMETER Runs
    How many runs. Defaults to 25, the exit condition.

.PARAMETER Configuration
    Build configuration. Defaults to Release, the pre-push gate's.

.PARAMETER RepoRoot
    The git working tree to measure. Defaults to the repository this script lives in.

.PARAMETER ResultsDir
    Where the runs write their results. Defaults to <git dir>/coverage-stability, emptied first.

.PARAMETER TestProjects
    The test projects to run. Defaults to $GatedTestProjects in scripts/test-projects.ps1.

.PARAMETER BuildCommand
    Runs the build; receives the configuration and must leave a non-zero $LASTEXITCODE on failure. Defaults to building
    Mayday.sln.

.PARAMETER TestRunCommand
    Receives a test project, the configuration, a test filter, a results file path and whether to collect coverage, as
    gate.ps1's does: runs the matching tests, writes their results there as TRX, and coverlet's report into a folder
    beside it. Defaults to dotnet test with coverage.runsettings.
#>
[CmdletBinding()]
param(
    [ValidateRange(1, 1000)]
    [int] $Runs = 25,
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release',
    [string] $RepoRoot,
    [string] $ResultsDir,
    [string[]] $TestProjects,
    [scriptblock] $BuildCommand = {
        param($Configuration)
        dotnet build Mayday.sln --configuration $Configuration --nologo --verbosity quiet
    },
    [scriptblock] $TestRunCommand = {
        param($Project, $Configuration, $Filter, $ResultsFile, $Coverage)
        $coverageArgs = if ($Coverage) { '--settings', 'coverage.runsettings', '--collect', 'XPlat Code Coverage' } else { @() }
        dotnet test $Project --configuration $Configuration --no-build --nologo --filter $Filter @coverageArgs `
            --logger "trx;LogFileName=$(Split-Path -Leaf $ResultsFile)" --results-directory (Split-Path $ResultsFile)
    }
)

$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
# Read here, not as the parameter's default: Windows PowerShell leaves $PSScriptRoot empty there.
if (-not $PSBoundParameters.ContainsKey('TestProjects')) {
    . (Join-Path $PSScriptRoot 'test-projects.ps1')
    $TestProjects = $GatedTestProjects
}
. (Join-Path $PSScriptRoot 'coverage.ps1')
Set-Location $RepoRoot

# As in gate.ps1: git variables inherited from a hook would point git at another repository.
'GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_COMMON_DIR', 'GIT_PREFIX', 'GIT_OBJECT_DIRECTORY',
    'GIT_ALTERNATE_OBJECT_DIRECTORIES' | ForEach-Object { Remove-Item -Path "Env:$_" -ErrorAction SilentlyContinue }

# The gate's hardware-free filter: its tier part is the guard against moving the robot. The flag is only a fallback,
# because the operator's user secrets override the environment.
$filter = 'Quarantine!=true&Tier!=Physical&Tier!=Manual'
$env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = 'False'
$cadenceTest = 'GivenTheRealClockAnd20MsPeriod_When100PeriodsRun_ThenMeanIsWithin1PercentAnd99PercentAreWithin1Ms'
if (-not $ResultsDir) { $ResultsDir = Join-Path (git rev-parse --absolute-git-dir) 'coverage-stability' }
Remove-Item -Recurse -Force -Path $ResultsDir -ErrorAction SilentlyContinue

Write-Host "== Build ($Configuration)"
$global:LASTEXITCODE = 0
& $BuildCommand $Configuration
if ($LASTEXITCODE -ne 0) {
    Write-Host "== FAILED: Build ($Configuration) (exit $LASTEXITCODE)"
    exit $LASTEXITCODE
}

$sourceFiles = Get-CoverageSourceFiles $RepoRoot
$covered = @{}      # "path:line" -> number of runs that covered it
$coverable = @{}    # "path:line" -> number of runs that reported it
$cadencePasses = 0
$measuredRuns = 0   # runs in which every project left a coverage report
$failures = @()
for ($i = 0; $i -lt $Runs; $i++) {
    Write-Host "== Run $($i + 1) of $Runs"
    $cadenceOutcomes = @()
    $complete = $true
    $projectRuns = for ($j = 0; $j -lt $TestProjects.Count; $j++) {
        $project = $TestProjects[$j]
        $resultsFile = Join-Path $ResultsDir "run-$i/project-$j/$([IO.Path]::GetFileNameWithoutExtension($project)).trx"
        # A failing test writes to stderr, which the Stop preference would make terminating; the TRX reports outcomes.
        $ErrorActionPreference = 'Continue'
        & $TestRunCommand $project $Configuration $filter $resultsFile $true | Out-Null
        $ErrorActionPreference = 'Stop'
        $results = if (Test-Path $resultsFile) {
            @(([xml](Get-Content -Path $resultsFile -Raw)).TestRun.Results.UnitTestResult | Where-Object { $_ })
        } else { @() }
        foreach ($result in $results) {
            if ($result.testName -match [regex]::Escape($cadenceTest)) { $cadenceOutcomes += $result.outcome }
            elseif ($result.outcome -ne 'Passed') { $failures += "run $($i + 1): $($result.outcome) $($result.testName)" }
        }
        $folder = [pscustomobject]@{ Name = $project; Folder = (Split-Path $resultsFile) }
        try { $coverageFile = Get-RunCoverageFile $folder }
        catch {
            # A crashed test host leaves no report. The run is listed and left out, so the series still finishes.
            $failures += "run $($i + 1): no coverage report from $project"
            $complete = $false
            continue
        }
        $report = Read-CoverletReport -Path $coverageFile -RepoRoot $RepoRoot -SourceFiles $sourceFiles
        [pscustomobject]@{ Name = $project; Lines = $report.Lines }
    }
    # Green only when the cadence test ran in this run and passed every time it ran.
    if ($cadenceOutcomes -and -not ($cadenceOutcomes | Where-Object { $_ -ne 'Passed' })) { $cadencePasses++ }
    # Part of a run's coverage would make every line the missing project covers look like a flip.
    if (-not $complete) { continue }
    $measuredRuns++
    foreach ($line in @(Merge-Coverage @($projectRuns))) {
        $key = "$($line.Path):$($line.Line)"
        $coverable[$key] = 1 + [int] $coverable[$key]
        if ($line.CoveredBy.Count -gt 0) { $covered[$key] = 1 + [int] $covered[$key] }
    }
}

$flipping = @(@(foreach ($key in $coverable.Keys) {
    $coveredRuns = [int] $covered[$key]
    if ($coverable[$key] -ne $measuredRuns) { [pscustomobject]@{ Key = $key; Text = "$key coverable in $($coverable[$key]) of $measuredRuns measured runs, covered in $coveredRuns" } }
    elseif ($coveredRuns -gt 0 -and $coveredRuns -lt $measuredRuns) { [pscustomobject]@{ Key = $key; Text = "$key covered in $coveredRuns of $measuredRuns measured runs" } }
}) | Sort-Object { ($_.Key -split ':')[0] }, { [int] ($_.Key -split ':')[1] })

Write-Host "== Coverage stability over $Runs runs ($Configuration, hardware-free, without the robot)"
Write-Host "   Runs with coverage from every project: $measuredRuns of $Runs"
Write-Host "   Flipping lines: $($flipping.Count)"
$flipping | ForEach-Object { Write-Host "   $($_.Text)" }
Write-Host "   Cadence test passed in $cadencePasses of $Runs runs"
if ($failures) {
    Write-Host "   Failed tests:"
    $failures | ForEach-Object { Write-Host "   $_" }
}
if ($flipping.Count -eq 0 -and $cadencePasses -eq $Runs -and -not $failures) {
    Write-Host "== Stable: no flipping line and $Runs green cadence runs."
    exit 0
}
Write-Host '== Not stable.'
exit 1
