<#
.SYNOPSIS
    Measures the coverage ratchet's baseline for origin/master in the background, before anyone pushes (MAY-170).

.DESCRIPTION
    The pre-push gate compares the branch with the hardware-free coverage of its merge-base with origin/master
    (ADR 0018), cached in <git common dir>/coverage-baseline. On a cache miss the push itself builds and tests the
    merge-base, which takes minutes. This script fills the cache for the commit origin/master points at, which is the
    merge-base of every branch cut from it or rebased onto it, so that push only reads the cache.

    Run without -Measure (the trigger, a Claude Code Stop hook), it returns at once: it does nothing when there is no
    upstream, the baseline is cached, or a measurement for it is running; otherwise it starts itself with -Measure in a
    hidden, detached process and exits. Its key is the one Invoke-CoverageCheck computes for that commit in this
    working tree: Release, the gate's hardware-free filter, `dotnet --version`, the coverage tooling and the gated test
    projects.

    With -Measure it takes the measurement's lock, then measures the commit with Get-CoverageBaseline, which writes
    the cache entry. The lock is
    <key>.lock in the cache folder, held open without sharing for the whole measurement: a second measurement of the
    same key cannot take it and exits, and a crashed one releases it with its process, so no lock goes stale. The run's
    output goes to <key>.log beside the cache entry. It runs only the hardware-free tests, never the robot's.

    The hardware-free tests cover the lines that set up the robot's adapter only when it is present, as it is in every
    push. The trigger therefore starts nothing without it, so the baseline is as strict as a push's own. A commit that
    does not build, or where a test fails twice, is not tried again.

    Never fails its caller: every outcome, an error included, exits 0.

.PARAMETER Measure
    Measure in this process instead of starting a detached one. The trigger passes it with -Commit.

.PARAMETER Commit
    With -Measure: the commit to measure. The trigger resolves it from -Upstream.
#>
[CmdletBinding()]
param(
    [switch] $Measure,
    [string] $Commit,
    [string] $RepoRoot,
    [string] $Upstream = 'origin/master',
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release',
    [string] $CacheDir
)

. (Join-Path $PSScriptRoot 'coverage.ps1')
. (Join-Path $PSScriptRoot 'robot-adapter.ps1')

# Invoke-CoverageCheck's filter, which the key holds: a different one would warm an entry no push reads. Its tier part
# is also the guard that measuring never moves the robot.
$CoverageWarmupFilter = 'Quarantine!=true&Tier!=Physical&Tier!=Manual'

# The commit Upstream points at, or nothing when this repository has no such ref.
function Resolve-CoverageWarmupCommit([string] $RepoRoot, [string] $Upstream) {
    $ErrorActionPreference = 'Continue'
    $resolved = git -C $RepoRoot rev-parse --verify --quiet "$Upstream^{commit}" 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $resolved) { return $null }
    "$resolved".Trim()
}

<#
.SYNOPSIS
    What warming Commit's baseline works on: { Commit; Configuration; TestProjects; Key; CacheDir; CacheFile;
    LockFile; LogFile; UnavailableFile; ResultsDir }.
.DESCRIPTION
    Key is Get-CoverageBaselineKey of Commit, as Invoke-CoverageCheck computes it in RepoRoot with the gate's
    hardware-free filter. CacheFile is the entry a push reads; LockFile, LogFile,
    UnavailableFile (why the commit could not be measured) and ResultsDir lie beside it.
#>
function Get-CoverageWarmupTarget {
    param(
        [string] $RepoRoot,
        [string] $Commit,
        [string] $Configuration,
        [string] $CacheDir,
        [string[]] $TestProjects,
        [scriptblock] $SdkVersionCommand = { dotnet --version }
    )
    $key = Get-CoverageBaselineKey -RepoRoot $RepoRoot -MergeBase $Commit -Configuration $Configuration `
        -Filter $CoverageWarmupFilter -SdkVersion (& $SdkVersionCommand) -TestProjects $TestProjects
    [pscustomobject]@{
        Commit = $Commit; Configuration = $Configuration; TestProjects = $TestProjects; Key = $key; CacheDir = $CacheDir
        CacheFile = Join-Path $CacheDir "$($key.Hash).json"
        LockFile = Join-Path $CacheDir "$($key.Hash).lock"
        LogFile = Join-Path $CacheDir "$($key.Hash).log"
        UnavailableFile = Join-Path $CacheDir "$($key.Hash).unavailable"
        ResultsDir = Join-Path $CacheDir "$($key.Hash)-results"
    }
}

<#
.SYNOPSIS
    The trigger: starts measuring Target's baseline unless it is cached, being measured, found impossible to measure
    before, or the robot is not connected. Returns the status: 'cached', 'running', 'unavailable: <why>',
    'robot not connected' or 'started'.
.PARAMETER StartCommand
    Receives Target and starts the measurement without waiting for it.
#>
function Start-CoverageWarmup {
    param($Target, [scriptblock] $StartCommand)
    if (Test-Path -LiteralPath $Target.CacheFile) { return 'cached' }
    $lock = Open-CoverageBaselineLock $Target.LockFile
    if (-not $lock) { return 'running' }
    $lock.Dispose()
    if (Test-Path -LiteralPath $Target.UnavailableFile) {
        return "unavailable: $((Get-Content -LiteralPath $Target.UnavailableFile -Raw).Trim())"
    }
    if (-not (Get-RobotAdapterPort)) { return 'robot not connected' }
    & $StartCommand $Target
    'started'
}

<#
.SYNOPSIS
    Measures Target's baseline and caches it, unless another process holds its lock. Returns the status: 'running',
    'cached', 'measured', or 'unavailable: <why>' when the commit does not build or a test fails twice there.
.DESCRIPTION
    Calls Get-CoverageBaseline with Target's key, configuration and test projects, RepoRoot's coverage.runsettings and
    the gate's hardware-free filter, with its results in Target.ResultsDir, which it removes afterwards. BuildCommand
    and TestRunCommand replace Get-CoverageBaseline's when given. When the commit itself cannot be measured, it writes why
    to Target.UnavailableFile, so the trigger does not build it again at every turn's end. A push still measures it.
#>
function Invoke-CoverageWarmupMeasurement {
    param($Target, [string] $RepoRoot, [scriptblock] $BuildCommand, [scriptblock] $TestRunCommand)
    $lock = Open-CoverageBaselineLock $Target.LockFile
    if (-not $lock) { return 'running' }
    try {
        $seams = @{}
        if ($BuildCommand) { $seams.BuildCommand = $BuildCommand }
        if ($TestRunCommand) { $seams.TestRunCommand = $TestRunCommand }
        # Cached when another measurement finished between the trigger's look and this lock.
        $baseline = Get-CoverageBaseline -RepoRoot $RepoRoot -MergeBase $Target.Commit -Key $Target.Key `
            -Configuration $Target.Configuration -TestProjects $Target.TestProjects -ResultsDir $Target.ResultsDir `
            -CacheDir $Target.CacheDir -Settings (Join-Path $RepoRoot 'coverage.runsettings') -Filter $CoverageWarmupFilter @seams
        if (-not $baseline.Unavailable) { return $baseline.Source }
        Set-Content -LiteralPath $Target.UnavailableFile -Value $baseline.Unavailable
        "unavailable: $($baseline.Unavailable)"
    }
    finally {
        Remove-Item -Recurse -Force -LiteralPath $Target.ResultsDir -ErrorAction SilentlyContinue
        $lock.Dispose()
    }
}

# Dot-sourced, as by the tests: the functions only.
if ($MyInvocation.InvocationName -eq '.') { return }

try {
    $ErrorActionPreference = 'Stop'
    if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
    Set-Location $RepoRoot
    # As in gate.ps1: a hook's inherited git location variables would override the repository found from RepoRoot.
    'GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_COMMON_DIR', 'GIT_PREFIX', 'GIT_OBJECT_DIRECTORY',
        'GIT_ALTERNATE_OBJECT_DIRECTORIES' | ForEach-Object { Remove-Item -Path "Env:$_" -ErrorAction SilentlyContinue }
    if (-not $CacheDir) {
        $commonDir = git -C $RepoRoot rev-parse --path-format=absolute --git-common-dir
        $CacheDir = Join-Path "$commonDir".Trim() 'coverage-baseline'
    }
    . (Join-Path $PSScriptRoot 'test-projects.ps1')

    if (-not $Measure) {
        $Commit = Resolve-CoverageWarmupCommit $RepoRoot $Upstream
        if (-not $Commit) { Write-Host "No $Upstream; nothing to warm."; exit 0 }
    }
    $target = Get-CoverageWarmupTarget -RepoRoot $RepoRoot -Commit $Commit -Configuration $Configuration `
        -CacheDir $CacheDir -TestProjects $GatedTestProjects

    if (-not $Measure) {
        $status = Start-CoverageWarmup $target {
            param($Target)
            # Start-Process opens it through the shell: it inherits no handle, so the caller's output pipe closes when
            # the caller exits, and it outlives the caller.
            Start-Process -FilePath powershell -WindowStyle Hidden -ArgumentList @(
                '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Measure',
                '-Commit', $Target.Commit, '-RepoRoot', "`"$RepoRoot`"", '-Configuration', $Target.Configuration,
                '-CacheDir', "`"$($Target.CacheDir)`"")
        }
        Write-Host "Coverage baseline of $Upstream ($Commit, key $($target.Key.Hash)): $status"
        exit 0
    }

    # Normal priority: below normal, the real-clock cadence test failed twice under load and nothing was cached.
    Start-Transcript -LiteralPath $target.LogFile -Append | Out-Null
    try {
        Write-Host "Warming the coverage baseline of $Commit ($Configuration, key $($target.Key.Hash)), process $PID"
        $status = Invoke-CoverageWarmupMeasurement -Target $target -RepoRoot $RepoRoot
        Write-Host "Coverage baseline of $Commit`: $status"
    }
    finally { Stop-Transcript | Out-Null }
}
catch { Write-Host "Coverage baseline warm-up failed: $($_.Exception.Message)" }
exit 0
