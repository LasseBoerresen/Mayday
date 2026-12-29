# C# coverage measuring for the pre-push gate (ADR 0018), dot-sourced by gate.ps1 and coverage-stability.ps1.
#
# Reads the coverlet JSON reports that coverage.runsettings makes the test runs write, normalizes their paths to the
# repository, merges them into a hardware-free set and a merged set (hardware-free plus physical), and reports covered
# and coverable lines per production project. With the merge-base's baseline it then checks the coverage ratchet
# (quality-gates/coverage-ratchet.ps1), which fails only in Enforce mode; a report it cannot produce throws.

. (Join-Path $PSScriptRoot '..\quality-gates\coverage-ratchet.ps1')

# The files git tracks or could track (not ignored), keyed by lower-case repo-relative path, with git's spelling.
# Coverage of any other file, such as generated obj/*.g.cs, is dropped.
function Get-CoverageSourceFiles([string] $RepoRoot) {
    $files = @{}
    git -C $RepoRoot ls-files --cached --others --exclude-standard | ForEach-Object { $files[$_.ToLowerInvariant()] = $_ }
    $files
}

<#
.SYNOPSIS
    Reads one coverlet JSON report.
.DESCRIPTION
    Returns the assemblies the report names (without extension) and one line record per coverable line,
    { Assembly; Path; Line; Covered }. Path is repo-relative with forward slashes. Lines in files outside RepoRoot or
    ignored by git (such as generated files) are dropped; untracked files git does not ignore are kept. A line several methods report (a lambda, an
    iterator) is covered when any of them hit it.
.PARAMETER SourceFiles
    The result of Get-CoverageSourceFiles for RepoRoot; read from git when not given.
#>
function Read-CoverletReport {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $RepoRoot,
        [hashtable] $SourceFiles
    )
    if (-not $SourceFiles) { $SourceFiles = Get-CoverageSourceFiles $RepoRoot }
    $root = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/') + '\'
    $report = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    $assemblies = @()
    $lines = @{}
    foreach ($assembly in $report.PSObject.Properties) {
        $assemblyName = [IO.Path]::GetFileNameWithoutExtension($assembly.Name)
        $assemblies += $assemblyName
        foreach ($file in $assembly.Value.PSObject.Properties) {
            $full = [IO.Path]::GetFullPath($file.Name)
            if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { continue }
            $relative = $SourceFiles[$full.Substring($root.Length).Replace('\', '/').ToLowerInvariant()]
            if (-not $relative) { continue }
            foreach ($class in $file.Value.PSObject.Properties) {
                foreach ($method in $class.Value.PSObject.Properties) {
                    foreach ($line in $method.Value.Lines.PSObject.Properties) {
                        $key = "$relative|$($line.Name)"
                        $covered = [int] $line.Value -gt 0
                        if ($lines.ContainsKey($key)) { if ($covered) { $lines[$key].Covered = $true } }
                        else {
                            $lines[$key] = [pscustomobject]@{
                                Assembly = $assemblyName; Path = $relative; Line = [int] $line.Name; Covered = $covered
                            }
                        }
                    }
                }
            }
        }
    }
    [pscustomobject]@{ Assemblies = $assemblies; Lines = @($lines.Values | Sort-Object Path, Line) }
}

<#
.SYNOPSIS
    Merges the line records of several test runs.
.DESCRIPTION
    Receives runs as { Name; Lines }, Lines as Read-CoverletReport returns them. A line is coverable when any run
    reports it and covered when any run hit it, whichever test project's run reported its assembly. Returns one record
    per line, { Assembly; Path; Line; CoveredBy }, sorted by path and line, CoveredBy naming the runs that hit it.
#>
function Merge-Coverage {
    param([object[]] $Runs)
    $merged = @{}
    foreach ($run in $Runs) {
        foreach ($record in $run.Lines) {
            $key = "$($record.Path)|$($record.Line)"
            $line = $merged[$key]
            if (-not $line) {
                $line = @{ Assembly = $record.Assembly; Path = $record.Path; Line = $record.Line; CoveredBy = New-Object System.Collections.Generic.List[string] }
                $merged[$key] = $line
            }
            if ($record.Covered -and -not $line.CoveredBy.Contains($run.Name)) { $line.CoveredBy.Add($run.Name) }
        }
    }
    $merged.Values | ForEach-Object {
        [pscustomobject]@{ Assembly = $_.Assembly; Path = $_.Path; Line = $_.Line; CoveredBy = [string[]] $_.CoveredBy.ToArray() }
    } | Sort-Object Path, Line
}

<#
.SYNOPSIS
    The production projects of Mayday.sln: every .csproj whose name does not end in Tests.
.DESCRIPTION
    Returns { Name; Folder; Assembly } per project, Folder repo-relative with forward slashes, Assembly the project's
    AssemblyName or else its file name. Solution folders are skipped.
#>
function Get-ProductionProjects([string] $RepoRoot) {
    $solution = Get-Content -LiteralPath (Join-Path $RepoRoot 'Mayday.sln') -Raw
    foreach ($match in [regex]::Matches($solution, '(?m)^Project\("[^"]+"\) = "([^"]+)", "([^"]+\.csproj)"')) {
        $name = $match.Groups[1].Value
        if ($name -like '*Tests') { continue }
        $projectPath = $match.Groups[2].Value.Replace('\', '/')
        $assembly = Select-String -LiteralPath (Join-Path $RepoRoot $projectPath) -Pattern '<AssemblyName>([^<]+)<' |
            ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -First 1
        if (-not $assembly) { $assembly = [IO.Path]::GetFileNameWithoutExtension($projectPath) }
        [pscustomobject]@{ Name = $name; Folder = ($projectPath -replace '/[^/]+$', ''); Assembly = $assembly }
    }
}

# The coverlet report a run wrote: coverlet puts it in a folder named by a fresh GUID inside the run's results folder,
# and the TRX logger copies it deeper, under its own folder, so only the first level counts.
function Get-RunCoverageFile($Run) {
    $reports = @(Get-ChildItem -LiteralPath $Run.Folder -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'coverage.json' } | Where-Object { Test-Path -LiteralPath $_ })
    if ($reports.Count -ne 1) {
        throw "$($Run.Name): expected one coverage report under $($Run.Folder), found $($reports.Count)."
    }
    $reports[0]
}

# Covered and coverable lines of the given merged lines, as "covered/coverable (percent)".
function Format-CoverageCount([object[]] $Lines) {
    $coverable = $Lines.Count
    $covered = @($Lines | Where-Object { $_.CoveredBy.Count -gt 0 }).Count
    $percent = if ($coverable) { 100.0 * $covered / $coverable } else { 0 }
    [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0}/{1} ({2:0.0}%)', $covered, $coverable, $percent)
}

<#
.SYNOPSIS
    The summary lines: covered and coverable lines per production project, hardware-free and merged, the production
    projects no run reported, and the report path.
#>
function Format-CoverageReportSummary {
    param([object[]] $Projects, [object[]] $HardwareFree, [object[]] $Merged, [string[]] $ReportedAssemblies, [string] $ReportPath,
        [string] $Title = '== C# coverage (report only: coverage never fails the gate)')
    $width = [Math]::Max(7, ($Projects | ForEach-Object { $_.Name.Length } | Measure-Object -Maximum).Maximum)
    $Title
    '   {0}  {1,-22}  {2}' -f 'Project'.PadRight($width), 'Hardware-free', 'Merged'
    $unmeasured = @($Projects | Where-Object { $ReportedAssemblies -notcontains $_.Assembly } | ForEach-Object { $_.Name })
    foreach ($project in $Projects) {
        if ($unmeasured -contains $project.Name) { $hardwareFreeCount = $mergedCount = 'not measured' }
        else {
            $hardwareFreeCount = Format-CoverageCount @($HardwareFree | Where-Object { $_.Assembly -eq $project.Assembly })
            $mergedCount = Format-CoverageCount @($Merged | Where-Object { $_.Assembly -eq $project.Assembly })
        }
        '   {0}  {1,-22}  {2}' -f $project.Name.PadRight($width), $hardwareFreeCount, $mergedCount
    }
    if ($unmeasured) { "   Not measured (no test run reports its assembly): $($unmeasured -join ', ')" }
    "   Full report: $ReportPath"
}

<#
.SYNOPSIS
    Writes the coverage report of a pre-push gate's test runs and prints its summary.
.DESCRIPTION
    Receives the gate's runs as { Name; Project; Physical; Quarantined; Folder }. Reads the coverlet report of every run
    that is not quarantined, builds the hardware-free set (the runs that are not physical) and the merged set (all of
    them), writes <ResultsDir>/coverage/report.txt with every coverable line and the runs that covered it, and prints
    the summary last. Never fails on coverage. Throws when the report cannot be produced, such as when a run that is
    not quarantined left no coverage report. With -PassThru it returns { HardwareFree; Merged; ReportedAssemblies;
    ReportPath } for Invoke-CoverageCheck; -Enforced only drops "report only" from the report's and summary's titles.
#>
function Invoke-CoverageReport {
    param([string] $RepoRoot, [string] $ResultsDir, [object[]] $Runs, [switch] $PassThru, [switch] $Enforced)
    $sourceFiles = Get-CoverageSourceFiles $RepoRoot
    $measured = @(foreach ($run in @($Runs | Where-Object { -not $_.Quarantined })) {
        $report = Read-CoverletReport -Path (Get-RunCoverageFile $run) -RepoRoot $RepoRoot -SourceFiles $sourceFiles
        [pscustomobject]@{ Name = $run.Name; Physical = [bool] $run.Physical; Assemblies = $report.Assemblies; Lines = $report.Lines }
    })
    $hardwareFree = @(Merge-Coverage @($measured | Where-Object { -not $_.Physical }))
    $merged = @(Merge-Coverage $measured)
    $hardwareFreeRuns = @($measured | Where-Object { -not $_.Physical } | ForEach-Object { $_.Name })
    $reportedAssemblies = @($measured | ForEach-Object { $_.Assemblies } | Sort-Object -Unique)

    $reportPath = Join-Path $ResultsDir 'coverage/report.txt'
    New-Item -ItemType Directory -Force -Path (Split-Path $reportPath) | Out-Null
    $titles = @{}
    if ($Enforced) { $titles.Title = '== C# coverage per production project' }
    $summary = @(Format-CoverageReportSummary -Projects @(Get-ProductionProjects $RepoRoot) -HardwareFree $hardwareFree `
        -Merged $merged -ReportedAssemblies $reportedAssemblies -ReportPath $reportPath @titles)
    $body = foreach ($line in $merged) {
        $state = if ($line.CoveredBy.Count -eq 0) { 'uncovered' }
            elseif (@($line.CoveredBy | Where-Object { $hardwareFreeRuns -contains $_ }).Count -eq 0) { "covered by physical runs only: $($line.CoveredBy -join '; ')" }
            else { "covered by: $($line.CoveredBy -join '; ')" }
        "$($line.Path):$($line.Line) [$($line.Assembly)] $state"
    }
    $header = @(
        $(if ($Enforced) { 'C# coverage report (ADR 0018).' } else { 'C# coverage report (ADR 0018), report only.' })
        "Hardware-free runs: $($hardwareFreeRuns -join '; ')"
        "Physical runs: $((@($measured | Where-Object { $_.Physical } | ForEach-Object { $_.Name })) -join '; ')"
        'Every coverable line of the merged set, with the runs that covered it:'
    )
    [IO.File]::WriteAllLines($reportPath, [string[]] (@($header) + @($body) + @('') + $summary))
    $summary | ForEach-Object { Write-Host $_ }
    if ($PassThru) {
        [pscustomobject]@{ HardwareFree = $hardwareFree; Merged = $merged; ReportedAssemblies = $reportedAssemblies; ReportPath = $reportPath }
    }
}

# ---- The ratchet: the merge-base's baseline and the comparison with it (MAY-119) ----

<#
.SYNOPSIS
    The commit the branch started from: git merge-base HEAD <Upstream>. Never fetches; throws "fetch origin first" when
    there is none.
#>
function Get-CoverageMergeBase([string] $RepoRoot, [string] $Upstream = 'origin/master') {
    # git's stderr carries no verdict here; under Stop it would end the step (see the native stderr pitfall).
    $ErrorActionPreference = 'Continue'
    $mergeBase = git -C $RepoRoot merge-base HEAD $Upstream 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $mergeBase) {
        throw "No merge-base of HEAD and ${Upstream}: fetch origin first (git fetch origin)."
    }
    "$mergeBase".Trim()
}

<#
.SYNOPSIS
    The key a merge-base measurement is comparable by: { Parts; Hash }.
.DESCRIPTION
    Parts, in order: the merge-base, the configuration, the test filter, the .NET SDK version, a hash of the coverage
    tooling (coverage.runsettings, scripts/coverage.ps1 and quality-gates/coverage-ratchet.ps1, line endings ignored) and
    the gated test projects. Hash is the first 16 hex digits of their SHA-256: the cache entry's name.
#>
function Get-CoverageBaselineKey {
    param([string] $RepoRoot, [string] $MergeBase, [string] $Configuration, [string] $Filter, [string] $SdkVersion, [string[]] $TestProjects)
    $sha = [Security.Cryptography.SHA256]::Create()
    $hex = { param([string] $Text) -join ($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)) | ForEach-Object { $_.ToString('x2') }) }
    $tooling = foreach ($file in 'coverage.runsettings', 'scripts/coverage.ps1', 'quality-gates/coverage-ratchet.ps1') {
        "$file`n" + ((Get-Content -LiteralPath (Join-Path $RepoRoot $file) -Raw) -replace "`r`n", "`n")
    }
    $parts = [ordered]@{
        MergeBase = $MergeBase; Configuration = $Configuration; Filter = $Filter; Sdk = "$SdkVersion".Trim()
        Tooling = (& $hex ($tooling -join "`n")).Substring(0, 16); TestProjects = $TestProjects -join ';'
    }
    $text = ($parts.Keys | ForEach-Object { "$_=$($parts[$_])" }) -join "`n"
    [pscustomobject]@{ Parts = $parts; Hash = (& $hex $text).Substring(0, 16) }
}

<#
.SYNOPSIS
    The coverlet.collector version each test project under Root resolved, read from its obj/project.assets.json after a
    build; 'none' when it resolved none. Projects missing under Root are left out.
#>
function Get-CoverletVersions([string] $Root, [string[]] $TestProjects) {
    $versions = [ordered]@{}
    foreach ($project in $TestProjects) {
        $projectFile = Join-Path $Root $project
        if (-not (Test-Path -LiteralPath $projectFile)) { continue }
        $assets = Join-Path (Split-Path $projectFile) 'obj/project.assets.json'
        if (-not (Test-Path -LiteralPath $assets)) { throw "$project has no obj/project.assets.json under ${Root}: build it first." }
        $library = (Get-Content -LiteralPath $assets -Raw | ConvertFrom-Json).libraries.PSObject.Properties.Name |
            Where-Object { $_ -like 'coverlet.collector/*' } | Select-Object -First 1
        $versions[$project] = if ($library) { ($library -split '/')[1] } else { 'none' }
    }
    $versions
}

# What breaks a merge-base test run: its first failing test, or the run itself when it reported none. Nothing when it
# passed. A skipped test is no failure there: only the branch's gate judges skips.
function Get-BaselineRunFailure([string] $Project, [string] $ResultsFile, [int] $ExitCode) {
    if (-not (Test-Path -LiteralPath $ResultsFile)) { return "$Project (no results, exit $ExitCode)" }
    $results = @(([xml](Get-Content -LiteralPath $ResultsFile -Raw)).TestRun.Results.UnitTestResult | Where-Object { $_ })
    $failed = $results | Where-Object { $_.outcome -notin 'Passed', 'NotExecuted' } | Select-Object -First 1
    if ($failed) { return $failed.testName }
    if ($ExitCode -ne 0) { return "$Project (exit $ExitCode with no failing test reported)" }
}

<#
.SYNOPSIS
    Takes the baseline measurement lock at Path (<CacheDir>/<key>.lock): the open file, which the caller disposes to
    release it, or nothing when another process holds it.
#>
function Open-CoverageBaselineLock([string] $Path) {
    New-Item -ItemType Directory -Force -Path (Split-Path $Path) | Out-Null
    # Not shared, so the handle is the lock; the operating system closes it when its process ends, however it ends.
    try { [IO.File]::Open($Path, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None) }
    catch { $null }
}

<#
.SYNOPSIS
    Waits while another process, a warm-up, holds the baseline lock at LockFile: returns 'waited' once it is released,
    'timed out' when Timeout passes first, and nothing when no one held it.
.DESCRIPTION
    A lock is released when its measurement ends, whether it cached the baseline or not, and when its process dies, so
    the caller reads the cache afterwards and measures itself on a miss. It never creates LockFile when it is missing.
#>
function Wait-CoverageBaselineLock {
    param([string] $LockFile, [TimeSpan] $Timeout = [TimeSpan]::FromMinutes(15))
    if (-not (Test-Path -LiteralPath $LockFile)) { return }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $waited = $false
    while ($true) {
        $lock = Open-CoverageBaselineLock $LockFile
        if ($lock) {
            $lock.Dispose()
            if ($waited) { return 'waited' } else { return }
        }
        if ($clock.Elapsed -ge $Timeout) { return 'timed out' }
        if (-not $waited) {
            Write-Host "   A warm-up is measuring this baseline; waiting up to $([math]::Ceiling($Timeout.TotalMinutes)) min for it."
        }
        $waited = $true
        # A file lock has no wait handle; polling once a second costs nothing beside a measurement of minutes.
        Start-Sleep -Seconds 1
    }
}

<#
.SYNOPSIS
    Keeps the Keep newest baseline entries in CacheDir, by last write time, and deletes the others with their lock,
    log and results folder. Once there are Keep entries, the files of a key that never got one, such as a commit that does
    not build, go too when they are older than all of them. Files whose lock another process holds are never deleted. A
    missing CacheDir is no error.
#>
function Remove-StaleCoverageBaselines {
    param([string] $CacheDir, [int] $Keep = 5)
    if (-not (Test-Path -LiteralPath $CacheDir)) { return }
    $entries = @(Get-ChildItem -LiteralPath $CacheDir -File | Where-Object { $_.Extension -eq '.json' } |
        Sort-Object LastWriteTime -Descending)
    $stale = @($entries | Select-Object -Skip $Keep | ForEach-Object { $_.BaseName })
    if ($entries.Count -ge $Keep) {
        $oldestKept = $entries[$Keep - 1].LastWriteTime
        $stale += @(Get-ChildItem -LiteralPath $CacheDir -File |
            Where-Object { $_.Extension -in '.lock', '.log', '.unavailable' -and $_.LastWriteTime -lt $oldestKept } |
            ForEach-Object { $_.BaseName } | Where-Object { $_ -notin $entries.BaseName })
    }
    foreach ($key in @($stale | Select-Object -Unique)) {
        $lockFile = Join-Path $CacheDir "$key.lock"
        $lock = Open-CoverageBaselineLock $lockFile
        if (-not $lock) { continue }
        try {
            # Holding the lock keeps a measurement of this key from starting while its files go.
            Remove-Item -Recurse -Force -ErrorAction SilentlyContinue -LiteralPath @(
                'json', 'log', 'unavailable' | ForEach-Object { Join-Path $CacheDir "$key.$_" }
                Join-Path $CacheDir "$key-results")
        }
        finally { $lock.Dispose() }
        Remove-Item -Force -ErrorAction SilentlyContinue -LiteralPath $lockFile
    }
}

<#
.SYNOPSIS
    The merge-base's hardware-free coverage, from the cache or measured in a temporary worktree without the robot.
.DESCRIPTION
    Returns { Source; Lines; CoverletVersions; Unavailable }. Source is 'cached' or 'measured'; Lines the merged
    hardware-free set as Merge-Coverage returns it, each line naming the merge-base runs that covered it.

    The cache entry is <CacheDir>/<Key.Hash>.json. On a miss it checks MergeBase out with `git worktree add --detach`
    under the system temp folder (outside the repository, so MSBuild imports none of its files), builds it, and runs
    the hardware-free, non-quarantined tests of each of TestProjects that exists there, with Settings (the branch's
    coverage.runsettings) and MAYDAY_ROBOT_IS_CLEAR_TO_MOVE=False as a fallback. A project whose run fails runs once
    more. It normalizes the reports against the worktree, adds the coverlet versions the worktree resolved, writes the
    entry to a temporary file and renames it, keeps only the 5 newest entries in CacheDir (Remove-StaleCoverageBaselines),
    and removes the worktree in any case.

    When the merge-base does not build, a project's run fails twice, or no coverable line is measured, Unavailable says
    why and nothing is cached: the caller decides by mode.
.PARAMETER BuildCommand
    Receives the worktree root and the configuration and builds it, leaving a non-zero $LASTEXITCODE on failure.
.PARAMETER TestRunCommand
    Receives the worktree root, a test project, the configuration, the filter, a results file path and the runsettings
    path, runs the matching tests with coverage and writes their TRX there and coverlet's report into a folder beside it.
#>
function Get-CoverageBaseline {
    param(
        [string] $RepoRoot,
        [string] $MergeBase,
        $Key,
        [string] $Configuration,
        [string[]] $TestProjects,
        [string] $ResultsDir,
        [string] $CacheDir,
        [string] $Settings,
        # The gate's hardware-free filter: its tier part is the guard that measuring the merge-base never moves the robot.
        [string] $Filter = 'Quarantine!=true&Tier!=Physical&Tier!=Manual',
        [scriptblock] $BuildCommand = {
            param($Root, $Configuration)
            dotnet build (Join-Path $Root 'Mayday.sln') --configuration $Configuration --nologo --verbosity quiet --disable-build-servers
        },
        [scriptblock] $TestRunCommand = {
            param($Root, $Project, $Configuration, $Filter, $ResultsFile, $Settings)
            dotnet test (Join-Path $Root $Project) --configuration $Configuration --no-build --nologo --filter $Filter `
                --settings $Settings --collect 'XPlat Code Coverage' `
                --logger "trx;LogFileName=$(Split-Path -Leaf $ResultsFile)" --results-directory (Split-Path $ResultsFile)
        }
    )
    # Native commands' stderr carries no verdict here; exit codes and result files decide.
    $ErrorActionPreference = 'Continue'
    $cacheFile = Join-Path $CacheDir "$($Key.Hash).json"
    if (Test-Path -LiteralPath $cacheFile) {
        $entry = Get-Content -LiteralPath $cacheFile -Raw | ConvertFrom-Json
        $versions = [ordered]@{}
        foreach ($property in $entry.CoverletVersions.PSObject.Properties) { $versions[$property.Name] = $property.Value }
        $lines = @($entry.Lines | ForEach-Object {
            [pscustomobject]@{ Assembly = $_.Assembly; Path = $_.Path; Line = [int] $_.Line; CoveredBy = [string[]] @($_.CoveredBy | Where-Object { $_ }) }
        })
        return [pscustomobject]@{ Source = 'cached'; Lines = $lines; CoverletVersions = $versions; Unavailable = $null }
    }

    $unavailable = { param($Why) [pscustomobject]@{ Source = 'unavailable'; Lines = @(); CoverletVersions = [ordered]@{}; Unavailable = $Why } }
    $worktree = Join-Path ([IO.Path]::GetTempPath()) "mayday-coverage-baseline-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    $clearToMove = $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE
    Write-Host "   Measuring the merge-base $MergeBase without the robot (cache miss): build and hardware-free tests in $worktree"
    try {
        $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = 'False'
        git -C $RepoRoot worktree add --detach --quiet $worktree $MergeBase 2>&1 | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "git worktree add of the merge-base $MergeBase failed (exit $LASTEXITCODE)." }

        $global:LASTEXITCODE = 0
        & $BuildCommand $worktree $Configuration | Out-Host
        if ($LASTEXITCODE -ne 0) { return & $unavailable "the merge-base $MergeBase does not build (exit $LASTEXITCODE)" }

        $sourceFiles = Get-CoverageSourceFiles $worktree
        $runs = @()
        for ($j = 0; $j -lt $TestProjects.Count; $j++) {
            $project = $TestProjects[$j]
            if (-not (Test-Path -LiteralPath (Join-Path $worktree $project))) { continue }
            $failure = $null
            foreach ($attempt in 1, 2) {
                $folder = Join-Path $ResultsDir "baseline/project-$j-attempt-$attempt"
                Remove-Item -Recurse -Force -LiteralPath $folder -ErrorAction SilentlyContinue
                $resultsFile = Join-Path $folder "$([IO.Path]::GetFileNameWithoutExtension($project)).trx"
                $global:LASTEXITCODE = 0
                # The TRX file names a failing test; the runner's own output would only bury the summary.
                & $TestRunCommand $worktree $project $Configuration $Filter $resultsFile $Settings | Out-Null
                $failure = Get-BaselineRunFailure $project $resultsFile $LASTEXITCODE
                if (-not $failure) { break }
                if ($attempt -eq 1) { Write-Host "   $failure failed at the merge-base; running $project once more." }
            }
            if ($failure) { return & $unavailable "$failure fails twice at the merge-base $MergeBase" }
            $report = Read-CoverletReport -Path (Get-RunCoverageFile ([pscustomobject]@{ Name = $project; Folder = $folder })) `
                -RepoRoot $worktree -SourceFiles $sourceFiles
            $runs += [pscustomobject]@{ Name = "Hardware-free tests in $project"; Lines = $report.Lines }
        }
        $lines = @(Merge-Coverage $runs)
        # Paths that do not lie under the worktree are dropped, so a root spelled differently would measure nothing.
        if ($lines.Count -eq 0) { return & $unavailable "no coverable line was measured at the merge-base $MergeBase under $worktree" }
        $versions = Get-CoverletVersions $worktree $TestProjects

        New-Item -ItemType Directory -Force -Path $CacheDir | Out-Null
        $temporary = "$cacheFile.$([guid]::NewGuid().ToString('N')).tmp"
        [pscustomobject]@{ Key = $Key.Parts; CoverletVersions = $versions; Lines = $lines } |
            ConvertTo-Json -Depth 6 -Compress | Set-Content -LiteralPath $temporary -Encoding UTF8
        Move-Item -LiteralPath $temporary -Destination $cacheFile -Force
        Remove-StaleCoverageBaselines -CacheDir $CacheDir
        [pscustomobject]@{ Source = 'measured'; Lines = $lines; CoverletVersions = $versions; Unavailable = $null }
    }
    finally {
        $env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE = $clearToMove
        git -C $RepoRoot worktree remove --force $worktree 2>&1 | Out-Null
        if (Test-Path -LiteralPath $worktree) { Remove-Item -Recurse -Force -LiteralPath $worktree -ErrorAction SilentlyContinue }
        git -C $RepoRoot worktree prune 2>&1 | Out-Null
    }
}

<#
.SYNOPSIS
    Whether the branch changes nothing but coverlet.collector version lines in TestSupport/TestProject.props or a test
    .csproj, the only change allowed together with a coverlet upgrade.
#>
function Test-OnlyCoverletVersionChange([string] $DiffText, [string[]] $UntrackedFiles = @()) {
    if (@($UntrackedFiles | Where-Object { $_ }).Count -gt 0) { return $false }
    $changed = 0
    $inHunk = $false
    foreach ($line in ($DiffText -split "`r?`n")) {
        if ($line -match '^diff --git a/(.+) b/(.+)$') {
            $inHunk = $false
            foreach ($path in $Matches[1], $Matches[2]) {
                if ($path -ne 'TestSupport/TestProject.props' -and $path -notmatch '(^|/)[^/]+Tests\.csproj$') { return $false }
            }
        }
        elseif ($line.StartsWith('@@ ')) { $inHunk = $true }
        elseif ($inHunk -and ($line.StartsWith('+') -or $line.StartsWith('-'))) {
            if ($line -notmatch '^[+-]\s*<PackageReference\s+Include="coverlet\.collector"\s+Version="[^"]+"') { return $false }
            $changed++
        }
    }
    $changed -gt 0
}

<#
.SYNOPSIS
    The branch's changes since the merge-base, working tree included, as Get-ChangedLineMap reads them: `git diff -M
    -U0` with a/ and b/ prefixes and unquoted paths, whatever the user's git configuration says. Throws when git diff
    fails, since an empty diff would hold no changed line to diff coverage.
#>
function Get-BranchDiff([string] $RepoRoot, [string] $MergeBase) {
    $ErrorActionPreference = 'Continue'
    # diff.noprefix or diff.mnemonicPrefix would change the prefixes the parser recognises files by.
    $text = git -C $RepoRoot -c core.quotepath=false diff -M -U0 --no-color --no-ext-diff --src-prefix=a/ --dst-prefix=b/ $MergeBase
    if ($LASTEXITCODE -ne 0) { throw "git diff against the merge-base $MergeBase failed (exit $LASTEXITCODE)." }
    $text -join "`n"
}

# The paths coverage-exemptions.txt lists: one repo-relative path per line; blank lines and # comments are skipped.
function ConvertFrom-CoverageExemptions([string[]] $Text) {
    @($Text | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') })
}

<#
.SYNOPSIS
    The pre-push gate's coverage step: the coverage report, then the ratchet against the merge-base (ADR 0018).
.DESCRIPTION
    Writes and prints the report of Invoke-CoverageReport. Then compares the branch with the merge-base of HEAD and
    Upstream: the merge-base's hardware-free set (Get-CoverageBaseline, cached in <git common dir>/coverage-baseline;
    on a cache miss while a warm-up holds the baseline's lock, it first waits up to BaselineWaitTimeout for that
    warm-up and measures itself only when the wait times out or the warm-up cached nothing),
    the changed lines of `git diff -M -U0 <merge-base>` against the working tree plus the untracked files, and the
    exempt files of coverage-exemptions.txt on the branch and at the merge-base. It appends every violation to the report
    and prints the ratchet's summary last.

    No drop and coverability are skipped when the merge-base's measurement is unavailable (it does not build, or a
    test fails twice there) or when a test project resolves another coverlet.collector version than at the merge-base.
    An unavailable baseline is a warning, never a violation, in both modes (owner decision, MAY-119): a fix for a
    broken merge-base is pushed against that same merge-base, so failing would block the fix itself. Diff coverage and
    unmeasured projects are still checked. Another coverlet version is a CoverletChanged violation, unless the branch
    changes nothing but coverlet version lines, which only prints a notice.

    In Report mode it never fails on a violation. In Enforce mode it leaves $LASTEXITCODE at 1 when there is any. It
    throws when the report cannot be produced, there is no merge-base ("fetch origin first"), or git diff against it
    fails; the gate's coverage step then fails in both modes.
#>
function Invoke-CoverageCheck {
    param(
        [string] $RepoRoot,
        [string] $ResultsDir,
        [object[]] $Runs,
        [ValidateSet('Report', 'Enforce')] [string] $Mode = 'Report',
        [string] $Configuration = 'Release',
        [string] $Upstream = 'origin/master',
        [string] $CacheDir,
        [scriptblock] $SdkVersionCommand = { dotnet --version },
        [scriptblock] $BaselineBuildCommand,
        [scriptblock] $BaselineTestRunCommand,
        [TimeSpan] $BaselineWaitTimeout = [TimeSpan]::FromMinutes(15)
    )
    $branch = Invoke-CoverageReport -RepoRoot $RepoRoot -ResultsDir $ResultsDir -Runs $Runs -PassThru -Enforced:($Mode -eq 'Enforce')
    # From here on native commands' stderr carries no verdict; exit codes and explicit throws decide.
    $ErrorActionPreference = 'Continue'
    $filter = 'Quarantine!=true&Tier!=Physical&Tier!=Manual'
    $testProjects = @($Runs | ForEach-Object { $_.Project } | Select-Object -Unique)
    $mergeBase = Get-CoverageMergeBase $RepoRoot $Upstream
    if (-not $CacheDir) {
        $commonDir = git -C $RepoRoot rev-parse --path-format=absolute --git-common-dir
        $CacheDir = Join-Path "$commonDir".Trim() 'coverage-baseline'
    }
    $key = Get-CoverageBaselineKey -RepoRoot $RepoRoot -MergeBase $mergeBase -Configuration $Configuration `
        -Filter $filter -SdkVersion (& $SdkVersionCommand) -TestProjects $testProjects
    # A warm-up measuring this very baseline will cache it sooner than a second measurement here would.
    if (-not (Test-Path -LiteralPath (Join-Path $CacheDir "$($key.Hash).json"))) {
        $wait = Wait-CoverageBaselineLock -LockFile (Join-Path $CacheDir "$($key.Hash).lock") -Timeout $BaselineWaitTimeout
        if ($wait -eq 'timed out') { Write-Host "   The warm-up's wait timed out; measuring the baseline here." }
    }
    $seams = @{}
    if ($BaselineBuildCommand) { $seams.BuildCommand = $BaselineBuildCommand }
    if ($BaselineTestRunCommand) { $seams.TestRunCommand = $BaselineTestRunCommand }
    $baseline = Get-CoverageBaseline -RepoRoot $RepoRoot -MergeBase $mergeBase -Key $key -Configuration $Configuration `
        -TestProjects $testProjects -ResultsDir $ResultsDir -CacheDir $CacheDir `
        -Settings (Join-Path $RepoRoot 'coverage.runsettings') -Filter $filter @seams

    $diff = Get-BranchDiff $RepoRoot $mergeBase
    $untracked = @(git -C $RepoRoot -c core.quotepath=false ls-files --others --exclude-standard)
    $violations = @()
    $notices = @()
    $warnings = @()
    $skipBaseline = $false
    if ($baseline.Unavailable) {
        $skipBaseline = $true
        $warnings += "baseline unavailable: $($baseline.Unavailable); no drop and coverability not checked"
    }
    else {
        $branchVersions = Get-CoverletVersions $RepoRoot $testProjects
        $differing = @($baseline.CoverletVersions.Keys | Where-Object { $branchVersions.Contains($_) -and $branchVersions[$_] -ne $baseline.CoverletVersions[$_] } |
            ForEach-Object { "$_ $($baseline.CoverletVersions[$_]) -> $($branchVersions[$_])" })
        if ($differing) {
            $skipBaseline = $true
            if (Test-OnlyCoverletVersionChange $diff $untracked) {
                $notices += "coverlet changed ($($differing -join ', ')): no drop and coverability not checked"
            }
            else {
                $violations += [pscustomobject]@{ Kind = 'CoverletChanged'; Path = ''; Line = $null
                    Detail = "$($differing -join ', '); land the upgrade in a PR that changes nothing else" }
            }
        }
    }

    $exemptionsFile = Join-Path $RepoRoot 'coverage-exemptions.txt'
    $exemptions = if (Test-Path -LiteralPath $exemptionsFile) { ConvertFrom-CoverageExemptions (Get-Content -LiteralPath $exemptionsFile) } else { @() }
    $baseExemptions = ConvertFrom-CoverageExemptions @(git -C $RepoRoot show "${mergeBase}:coverage-exemptions.txt" 2>$null)
    $global:LASTEXITCODE = 0
    $comparison = Compare-Coverage -Base $baseline.Lines -BranchHardwareFree $branch.HardwareFree -BranchMerged $branch.Merged `
        -ChangedLines (Get-ChangedLineMap -DiffText $diff -UntrackedFiles $untracked) -Exemptions $exemptions `
        -BaseExemptions $baseExemptions -ProductionProjects @(Get-ProductionProjects $RepoRoot) `
        -ReportedAssemblies $branch.ReportedAssemblies -SourceFiles @(git -C $RepoRoot ls-files --cached --others --exclude-standard) `
        -SkipBaseline:$skipBaseline
    $violations += @($comparison.Violations)
    $notices += @($comparison.Notices)

    $summary = @(Format-CoverageSummary -Violations $violations -Notices $notices -Warnings $warnings -Mode $Mode -MergeBase $mergeBase `
        -Key $key.Hash -BaselineSource $baseline.Source -ReportPath $branch.ReportPath)
    $details = @(
        ''
        "Coverage ratchet against the merge-base $mergeBase ($Mode mode), baseline $($baseline.Source), key $($key.Hash):"
        $key.Parts.Keys | ForEach-Object { "  $_ = $($key.Parts[$_])" }
        "Violations: $($violations.Count)"
        $violations | ForEach-Object {
            $where = if ($_.Line) { "$($_.Path):$($_.Line)" } else { $_.Path }
            "  $($_.Kind) $where $($_.Detail)".TrimEnd()
        }
        $warnings | ForEach-Object { "WARNING: $_" }
        $notices | ForEach-Object { "Notice: $_" }
        ''
    ) + $summary
    [IO.File]::AppendAllLines($branch.ReportPath, [string[]] $details)
    $summary | ForEach-Object { Write-Host $_ }
    $global:LASTEXITCODE = if ($Mode -eq 'Enforce' -and $violations.Count -gt 0) { 1 } else { 0 }
}
