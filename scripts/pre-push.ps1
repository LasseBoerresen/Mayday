<#
.SYNOPSIS
    git pre-push hook: skips the gate for a documentation-only push, otherwise runs the full gate with the robot.

.DESCRIPTION
    Reads the refs being pushed from standard input, one line per ref as git writes them:
    "<local ref> <local sha> <remote ref> <remote sha>". A push is documentation-only when every file changed by
    every pushed ref is Markdown or lies under docs/, knowledge/ or Media/. Such a push needs no build or tests and
    passes at once. Any other push runs scripts/gate.ps1 in Release with -Physical and -CoverageMode Enforce, so the
    coverage ratchet's violations fail it (ADR 0018), and its exit code decides the push.

    Before that, a pushed branch that changes a VISION.md fails when it also changes any other file, because a vision
    change stands alone in its pull request (ADR 0017). This compares the whole branch with its merge-base with
    -Upstream, not only the pushed commits, so a vision change pushed earlier is still seen.

    A ref is compared with the remote's commit when the remote already has one this repository knows, otherwise
    (a new branch) with its merge-base with -Upstream. Deleting a remote ref changes no files. When no ref line
    arrives at all, which git never sends, the input is taken as lost and the full gate runs.

.PARAMETER RepoRoot
    The git working tree being pushed. Defaults to the repository this script lives in.

.PARAMETER Upstream
    The branch a new branch is compared with. Defaults to origin/master.

.PARAMETER GateScript
    The gate to run for a push that is not documentation-only. The script tests replace it with a fake.

.PARAMETER RefLines
    The pushed refs. Defaults to standard input, where git writes them; the script tests pass them directly.
#>
[CmdletBinding()]
param(
    [string] $RepoRoot,
    [string] $Upstream = 'origin/master',
    [string] $GateScript,
    [string[]] $RefLines
)

$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
if (-not $GateScript) { $GateScript = Join-Path $PSScriptRoot 'gate.ps1' }
if ($null -eq $RefLines) { $RefLines = [Console]::In.ReadToEnd() -split "`r?`n" }
Set-Location $RepoRoot

# As in gate.ps1: git sets these for hooks of a linked worktree, and they would override the repository found here.
'GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_COMMON_DIR', 'GIT_PREFIX', 'GIT_OBJECT_DIRECTORY',
    'GIT_ALTERNATE_OBJECT_DIRECTORIES' | ForEach-Object { Remove-Item -Path "Env:$_" -ErrorAction SilentlyContinue }

$noCommit = '0' * 40

function Test-DocumentationFile([string] $Path) {
    $Path -match '\.md$' -or $Path -match '^(docs|knowledge|Media)/'
}

function Test-VisionFile([string] $Path) {
    $Path -match '(^|/)VISION\.md$'
}

function Get-BranchFiles([string] $LocalSha) {
    $ErrorActionPreference = 'Continue'
    $base = git merge-base $Upstream $LocalSha
    if (-not $base) { throw "Cannot find where $LocalSha leaves $Upstream; fetch it first." }
    # A rename lists only its new path by default, which would hide a VISION.md moved away.
    git diff --name-only --no-renames $base $LocalSha
}

function Get-ChangedFiles([string] $LocalSha, [string] $RemoteSha) {
    $ErrorActionPreference = 'Continue'
    git cat-file -e "$RemoteSha^{commit}" 2>$null
    $base = if ($RemoteSha -ne $noCommit -and $LASTEXITCODE -eq 0) { $RemoteSha } else { git merge-base $Upstream $LocalSha }
    if (-not $base) { throw "Cannot find where $LocalSha leaves $Upstream; fetch it first." }
    git diff --name-only $base $LocalSha
}

$refs = @($RefLines | Where-Object { $_ -and $_.Trim() })
$changed = foreach ($line in $refs) {
    $null, $localSha, $null, $remoteSha = $line.Trim() -split '\s+'
    if ($localSha -ne $noCommit) { Get-ChangedFiles $localSha $remoteSha }
}

$mixedVision = foreach ($line in $refs) {
    $localRef, $localSha, $null = $line.Trim() -split '\s+'
    if ($localSha -eq $noCommit) { continue }
    $branchFiles = @(Get-BranchFiles $localSha)
    $others = @($branchFiles | Where-Object { -not (Test-VisionFile $_) })
    if ($others.Count -gt 0 -and $others.Count -lt $branchFiles.Count) {
        "$localRef changes $(($branchFiles | Where-Object { Test-VisionFile $_ }) -join ', ') together with $($others -join ', ')"
    }
}
if ($mixedVision) {
    Write-Host '== FAILED: a vision change stands alone; move it to a branch that changes nothing else (ADR 0017).'
    $mixedVision | ForEach-Object { Write-Host "   $_" }
    exit 1
}

$code = @($changed | Where-Object { -not (Test-DocumentationFile $_) })
# git runs this hook only with refs to send, so an empty list means its input never arrived: fail closed, run the gate.
if ($refs.Count -eq 0) {
    Write-Host '== No pushed ref was read from standard input; running the full gate.'
}
elseif ($code.Count -eq 0) {
    Write-Host '== Documentation-only push; the gate is not needed.'
    exit 0
}

& powershell -NoProfile -ExecutionPolicy Bypass -File $GateScript -Configuration Release -Physical -CoverageMode Enforce
exit $LASTEXITCODE
