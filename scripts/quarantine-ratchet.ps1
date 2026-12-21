<#
.SYNOPSIS
    Fails when the committed branch quarantines or skips a test that already exists where it left the upstream.

.DESCRIPTION
    Compares the C# files of the test projects at HEAD with those at the merge-base of HEAD and -Upstream: the files
    under the folder of each project in -TestProjects, and under Test/, where the tests lived before they were split
    into a project per production project, so a test moved out of Test/ keeps its history. The set of
    quarantined and skipped tests may only shrink (MAY-80, ADR 0011):

    - A test, or test class, that exists at the merge-base may not gain [Quarantine(...)], [Trait("Quarantine", ...)]
      or a Skip = ... in its test attribute.
    - A new test may arrive quarantined only if its reason names the Linear issue that will fix it (MAY-<number>).

    A test in a quarantined class counts as quarantined with the class's reason, so adding a test to such a class, or
    moving one into it, is checked like quarantining it directly.

    Tests are named Namespace.Class.Method (a class-level mark: Namespace.Class), so a test moved to another file in
    the same namespace keeps its identity, and classes of the same name in different namespaces stay apart.
    Exits 1 and lists every violation, or 0 when the ratchet holds.

.PARAMETER RepoRoot
    The git working tree whose HEAD is checked. Defaults to the repository this script lives in.

.PARAMETER Upstream
    The branch HEAD is compared with, at their merge-base. Defaults to origin/master.

.PARAMETER TestProjects
    The test projects whose folders are read, as paths relative to the repository root. Defaults to
    $GatedTestProjects in scripts/test-projects.ps1.
#>
[CmdletBinding()]
param(
    [string] $RepoRoot,
    [string] $Upstream = 'origin/master',
    [string[]] $TestProjects
)

$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
# Read here, not as the parameter's default: Windows PowerShell leaves $PSScriptRoot empty there.
if (-not $PSBoundParameters.ContainsKey('TestProjects')) {
    . (Join-Path $PSScriptRoot 'test-projects.ps1')
    $TestProjects = $GatedTestProjects
}
Set-Location $RepoRoot
. (Join-Path $PSScriptRoot 'quarantine-rules.ps1')

# The tests in the C# files of the test folders at Revision.
function Read-TestTree([string] $Revision) {
    $folders = @('Test') + @($TestProjects | ForEach-Object { (Split-Path -Parent $_).Replace('\', '/') }) | Sort-Object -Unique
    $files = [ordered]@{}
    git ls-tree -r --name-only $Revision -- @folders | Where-Object { $_ -match '\.cs$' } |
        ForEach-Object { $files[$_] = @(git show "${Revision}:$_") }
    Read-TestFiles $files
}

$base = git merge-base $Upstream HEAD
if (-not $base) { throw "No merge-base between HEAD and $Upstream; fetch $Upstream first." }

$violations = Get-QuarantineViolations (Read-TestTree $base) (Read-TestTree 'HEAD') $Upstream

if ($violations) {
    Write-Host 'Quarantine ratchet: the set of quarantined and skipped tests may only shrink.'
    $violations | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "== Quarantine ratchet holds against $Upstream."
exit 0
