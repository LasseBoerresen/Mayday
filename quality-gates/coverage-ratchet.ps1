# The coverage ratchet's comparison, dot-sourced. Portable: no repository-specific paths.
#
# The rule: after the branch, every uncovered line was already uncovered at the merge-base and is unchanged since.
# These functions are pure: they take git diff text and coverage records as data, read no files and run no tools.
# Whoever measures the coverage (in this repository scripts/coverage.ps1) passes the data in.

# One hunk header of `git diff -U0`: "@@ -<old start>[,<old count>] +<new start>[,<new count>] @@". A missing count is 1.
function ConvertFrom-HunkHeader([string] $Header) {
    if ($Header -notmatch '^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@') { throw "Not a hunk header: $Header" }
    [pscustomobject]@{
        OldStart = [int] $Matches[1]; OldCount = $(if ($Matches[2]) { [int] $Matches[2] } else { 1 })
        NewStart = [int] $Matches[3]; NewCount = $(if ($Matches[4]) { [int] $Matches[4] } else { 1 })
    }
}

<#
.SYNOPSIS
    Reads which lines a branch added or changed, and where its unchanged lines were at the merge-base.
.DESCRIPTION
    DiffText is the output of `git diff -M -U0 --no-color <merge-base>` (with core.quotepath=false), against the working
    tree; UntrackedFiles are the files git does not track yet, whose every line is new. Returns
    { Files; ByBasePath; Deleted }:
    - Files: per branch path, an entry { Path; BasePath; Hunks; AllNew }. BasePath is the file's path at the merge-base
      (the old name of a renamed file), empty for a new file. Files the branch does not change are absent: their lines
      and paths are the same as at the merge-base.
    - ByBasePath: the same entries keyed by their path at the merge-base.
    - Deleted: the merge-base paths of files the branch deletes.
    Moved lines are new where they arrive and gone where they left. Use Test-NewLine and ConvertTo-BranchLine to read an
    entry.
#>
function Get-ChangedLineMap {
    param([string] $DiffText, [string[]] $UntrackedFiles = @())
    $files = @{}
    $byBasePath = @{}
    $deleted = New-Object System.Collections.Generic.List[string]
    $block = $null
    $oldLeft = $newLeft = 0

    # Closes the block of one file: a file with no branch side is deleted; any other is an entry.
    $close = {
        if (-not $block) { return }
        if (-not $block.NewPath) { if ($block.OldPath) { $deleted.Add($block.OldPath) } }
        else {
            $entry = [pscustomobject]@{
                Path = $block.NewPath; BasePath = $block.OldPath; Hunks = $block.Hunks.ToArray(); AllNew = -not $block.OldPath
            }
            $files[$entry.Path] = $entry
            if ($entry.BasePath) { $byBasePath[$entry.BasePath] = $entry }
        }
    }

    foreach ($line in ($DiffText -split "`r?`n")) {
        # Inside a hunk every line is content, even one that looks like a header, until both sides are counted out.
        if ($oldLeft -gt 0 -or $newLeft -gt 0) {
            if ($line.StartsWith('-')) { $oldLeft-- }
            elseif ($line.StartsWith('+')) { $newLeft-- }
            elseif ($line.StartsWith(' ')) { $oldLeft--; $newLeft-- }
            continue
        }
        if ($line -match '^diff --git a/(.+) b/(.+)$') {
            & $close
            # A new or deleted file names /dev/null below; a pure rename names its paths only in rename lines.
            $block = @{ OldPath = $Matches[1]; NewPath = $Matches[2]; Hunks = New-Object System.Collections.Generic.List[object] }
        }
        elseif (-not $block) { continue }
        elseif ($line -match '^rename from (.+)$') { $block.OldPath = $Matches[1] }
        elseif ($line -match '^rename to (.+)$') { $block.NewPath = $Matches[1] }
        elseif ($line -eq '--- /dev/null' -or $line -match '^new file mode') { $block.OldPath = $null }
        elseif ($line -eq '+++ /dev/null' -or $line -match '^deleted file mode') { $block.NewPath = $null }
        elseif ($line -match '^--- a/(.+)$') { $block.OldPath = $Matches[1] }
        elseif ($line -match '^\+\+\+ b/(.+)$') { $block.NewPath = $Matches[1] }
        elseif ($line.StartsWith('@@ ')) {
            $hunk = ConvertFrom-HunkHeader $line
            $block.Hunks.Add($hunk)
            $oldLeft = $hunk.OldCount
            $newLeft = $hunk.NewCount
        }
    }
    & $close

    foreach ($path in $UntrackedFiles) {
        $files[$path] = [pscustomobject]@{ Path = $path; BasePath = $null; Hunks = @(); AllNew = $true }
    }
    [pscustomobject]@{ Files = $files; ByBasePath = $byBasePath; Deleted = [string[]] $deleted.ToArray() }
}

<#
.SYNOPSIS
    Whether a line of a branch file is new: added or changed by the branch. $Entry is one of Get-ChangedLineMap's Files.
#>
function Test-NewLine($Entry, [int] $Line) {
    if ($Entry.AllNew) { return $true }
    foreach ($hunk in $Entry.Hunks) {
        if ($hunk.NewCount -gt 0 -and $Line -ge $hunk.NewStart -and $Line -lt $hunk.NewStart + $hunk.NewCount) { return $true }
    }
    $false
}

<#
.SYNOPSIS
    The branch line a merge-base line of $Entry's file became, or nothing when the branch removed or changed it.
#>
function ConvertTo-BranchLine($Entry, [int] $BaseLine) {
    if ($Entry.AllNew) { return }
    $shift = 0
    foreach ($hunk in $Entry.Hunks) {
        # A hunk that removes nothing inserts after its OldStart; one that removes lines replaces OldStart onwards.
        $end = $hunk.OldStart + $hunk.OldCount
        if ($hunk.OldCount -gt 0 -and $BaseLine -ge $hunk.OldStart -and $BaseLine -lt $end) { return }
        $after = if ($hunk.OldCount -gt 0) { $BaseLine -ge $end } else { $BaseLine -gt $hunk.OldStart }
        if ($after) { $shift += $hunk.NewCount - $hunk.OldCount }
    }
    $BaseLine + $shift
}

<#
.SYNOPSIS
    Compares a branch's coverage with its merge-base's and returns the violations of the rule.
.DESCRIPTION
    Coverage records are { Path; Line; CoveredBy }: a coverable line of a repo-relative file and the test runs that
    covered it (none: uncovered). Base is the merge-base's hardware-free set, BranchHardwareFree the branch's, and
    BranchMerged the branch's hardware-free and physical runs together. ChangedLines is Get-ChangedLineMap's result.
    ProductionProjects are { Name; Folder; Assembly }; ReportedAssemblies the assemblies any branch run reported.
    SourceFiles are the branch's files; Exemptions and BaseExemptions the exempt paths on the branch and at the merge-base.

    Returns { Violations; Notices }. Violations are { Kind; Path; Line; Detail }, of the kinds:
    - UncoveredChangedLine: a new line, coverable in the merged set, that no run covered.
    - DroppedLine: an unchanged line the merge-base's hardware-free tests covered, coverable but uncovered in the
      branch's hardware-free set. Detail names the runs that covered it.
    - NoLongerCoverable: an unchanged line coverable at the merge-base that the branch's hardware-free set does not
      report, however the code was hidden from the tool.
    - UnmeasuredProject: the branch changes a .cs file of a production project whose assembly no run reported. Path is
      the project's folder.
    - MissingExemption: an exemption naming a file the branch does not have.
    Exempt files are skipped for the first three kinds. A file absent from the reports, such as one with only an
    interface, has no coverable line and is no violation. With -SkipBaseline, DroppedLine and NoLongerCoverable are not
    checked, for when the merge-base's measurement cannot be compared. Notices name each exemption added since the
    merge-base.
#>
function Compare-Coverage {
    param(
        [object[]] $Base = @(),
        [object[]] $BranchHardwareFree = @(),
        [object[]] $BranchMerged = @(),
        [Parameter(Mandatory)] $ChangedLines,
        [string[]] $Exemptions = @(),
        [string[]] $BaseExemptions = @(),
        [object[]] $ProductionProjects = @(),
        [string[]] $ReportedAssemblies = @(),
        [string[]] $SourceFiles = @(),
        [switch] $SkipBaseline
    )
    $violations = New-Object System.Collections.Generic.List[object]
    $add = { param($Kind, $Path, $Line, $Detail) $violations.Add([pscustomobject]@{ Kind = $Kind; Path = $Path; Line = $Line; Detail = $Detail }) }
    $exempt = @{}
    foreach ($path in $Exemptions) { $exempt[$path] = $true }

    foreach ($record in $BranchMerged) {
        if ($exempt[$record.Path] -or @($record.CoveredBy).Count -gt 0) { continue }
        $entry = $ChangedLines.Files[$record.Path]
        if ($entry -and (Test-NewLine $entry $record.Line)) { & $add 'UncoveredChangedLine' $record.Path $record.Line '' }
    }

    if (-not $SkipBaseline) {
        $branch = @{}
        foreach ($record in $BranchHardwareFree) { $branch["$($record.Path)|$($record.Line)"] = $record }
        $deleted = @{}
        foreach ($path in $ChangedLines.Deleted) { $deleted[$path] = $true }
        foreach ($record in $Base) {
            if ($deleted[$record.Path]) { continue }
            $entry = $ChangedLines.ByBasePath[$record.Path]
            if (-not $entry) {
                $entry = $ChangedLines.Files[$record.Path]
                # A file of the same name the branch created anew is not the merge-base's file.
                if ($entry -and $entry.BasePath -ne $record.Path) { continue }
            }
            $path = if ($entry) { $entry.Path } else { $record.Path }
            $line = if ($entry) { ConvertTo-BranchLine $entry $record.Line } else { $record.Line }
            if (-not $line -or $exempt[$path] -or $exempt[$record.Path]) { continue }
            $now = $branch["$path|$line"]
            if (-not $now) { & $add 'NoLongerCoverable' $path $line "coverable at the merge-base as $($record.Path):$($record.Line)" }
            elseif (@($record.CoveredBy).Count -gt 0 -and @($now.CoveredBy).Count -eq 0) {
                & $add 'DroppedLine' $path $line "covered at the merge-base by: $(@($record.CoveredBy) -join '; ')"
            }
        }
    }

    $changedSources = @($ChangedLines.Files.Keys) + @($ChangedLines.Deleted) | Where-Object { $_ -like '*.cs' }
    $unmeasured = [ordered]@{}
    foreach ($path in ($changedSources | Sort-Object)) {
        $project = $ProductionProjects | Where-Object { $path.StartsWith("$($_.Folder)/", [StringComparison]::Ordinal) } |
            Sort-Object { $_.Folder.Length } -Descending | Select-Object -First 1
        if ($project -and $ReportedAssemblies -notcontains $project.Assembly -and -not $unmeasured.Contains($project.Folder)) {
            $unmeasured[$project.Folder] = "$($project.Assembly): no test run reports its assembly, changed in $path"
        }
    }
    foreach ($folder in $unmeasured.Keys) { & $add 'UnmeasuredProject' $folder $null $unmeasured[$folder] }

    foreach ($path in $Exemptions) {
        if ($SourceFiles -cnotcontains $path) { & $add 'MissingExemption' $path $null 'no such file on the branch' }
    }
    $notices = @($Exemptions | Where-Object { $BaseExemptions -cnotcontains $_ } | ForEach-Object { "Exemption added since the merge-base: $_" })

    $order = @{ UncoveredChangedLine = 0; DroppedLine = 1; NoLongerCoverable = 2; UnmeasuredProject = 3; MissingExemption = 4 }
    [pscustomobject]@{
        Violations = @($violations | Sort-Object { $order[$_.Kind] }, Path, { [int] $_.Line })
        Notices = $notices
    }
}

# Per violation kind: the counting label and the label of one listed violation. The first four are always counted.
function Get-CoverageViolationKinds {
    [ordered]@{
        UncoveredChangedLine = 'Uncovered changed lines', 'uncovered changed line'
        DroppedLine = 'Dropped lines', 'dropped line'
        NoLongerCoverable = 'Lines no longer coverable', 'no longer coverable'
        UnmeasuredProject = 'Unmeasured projects', 'unmeasured project'
        MissingExemption = 'Exemptions naming a missing file', 'exemption names a missing file'
        CoverletChanged = 'Coverlet changed', 'coverlet changed'
    }
}

<#
.SYNOPSIS
    The fixed summary lines of a coverage comparison, printed last by the gate.
.DESCRIPTION
    The mode, the baseline (merge-base, key and whether it was cached or measured), each warning (something that was not
    checked, which never fails the push), the count of each violation kind
    (the four of the rule always, others when present), up to Limit violations as "path:line  kind", how many more the
    full report holds, the notices, and the report path last. Violations are { Kind; Path; Line; Detail }; a kind
    without a label here is listed under its own name.
#>
function Format-CoverageSummary {
    param(
        [object[]] $Violations = @(),
        [string[]] $Notices = @(),
        [string[]] $Warnings = @(),
        [ValidateSet('Report', 'Enforce')] [string] $Mode,
        [string] $MergeBase,
        [string] $Key,
        [string] $BaselineSource,
        [string] $ReportPath,
        [int] $Limit = 20
    )
    $Violations = @($Violations | Where-Object { $_ })
    $known = Get-CoverageViolationKinds
    if ($Mode -eq 'Report') { '== C# coverage ratchet (report only: violations do not fail this run)' }
    else { '== C# coverage ratchet (enforcing: any violation fails the push)' }
    "   Baseline: merge-base $MergeBase, key $Key, $BaselineSource"
    foreach ($warning in $Warnings) { "   WARNING: $warning" }
    $kinds = @($known.Keys) + @($Violations | ForEach-Object { $_.Kind } |
        Where-Object { -not $known.Contains($_) } | Sort-Object -Unique)
    $index = 0
    foreach ($kind in $kinds) {
        $count = @($Violations | Where-Object { $_.Kind -eq $kind }).Count
        $label = if ($known.Contains($kind)) { $known[$kind][0] } else { $kind }
        if ($index++ -lt 4 -or $count -gt 0) { "   ${label}: $count" }
    }
    foreach ($violation in @($Violations | Select-Object -First $Limit)) {
        $label = if ($known.Contains($violation.Kind)) { $known[$violation.Kind][1] } else { $violation.Kind }
        $text = if ($violation.Detail) { "${label}: $($violation.Detail)" } else { $label }
        $where = if ($violation.Line) { "$($violation.Path):$($violation.Line)" } else { $violation.Path }
        if ($where) { "   $where  $text" } else { "   $text" }
    }
    if ($Violations.Count -gt $Limit) { "   ... and $($Violations.Count - $Limit) more in the full report" }
    foreach ($notice in $Notices) { "   Notice: $notice" }
    "   Full report: $ReportPath"
}
