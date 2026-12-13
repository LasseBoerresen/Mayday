# C# coverage measuring for the pre-push gate (ADR 0018), dot-sourced by gate.ps1 and coverage-stability.ps1.
#
# Reads the coverlet JSON reports that coverage.runsettings makes the test runs write, normalizes their paths to the
# repository, merges them into a hardware-free set and a merged set (hardware-free plus physical), and reports covered
# and coverable lines per production project. It never fails on coverage: only a report it cannot produce throws.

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
    param([object[]] $Projects, [object[]] $HardwareFree, [object[]] $Merged, [string[]] $ReportedAssemblies, [string] $ReportPath)
    $width = [Math]::Max(7, ($Projects | ForEach-Object { $_.Name.Length } | Measure-Object -Maximum).Maximum)
    '== C# coverage (report only: coverage never fails the gate)'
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
    not quarantined left no coverage report.
#>
function Invoke-CoverageReport {
    param([string] $RepoRoot, [string] $ResultsDir, [object[]] $Runs)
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
    $summary = @(Format-CoverageReportSummary -Projects @(Get-ProductionProjects $RepoRoot) -HardwareFree $hardwareFree `
        -Merged $merged -ReportedAssemblies $reportedAssemblies -ReportPath $reportPath)
    $body = foreach ($line in $merged) {
        $state = if ($line.CoveredBy.Count -eq 0) { 'uncovered' }
            elseif (@($line.CoveredBy | Where-Object { $hardwareFreeRuns -contains $_ }).Count -eq 0) { "covered by physical runs only: $($line.CoveredBy -join '; ')" }
            else { "covered by: $($line.CoveredBy -join '; ')" }
        "$($line.Path):$($line.Line) [$($line.Assembly)] $state"
    }
    $header = @(
        'C# coverage report (ADR 0018), report only.'
        "Hardware-free runs: $($hardwareFreeRuns -join '; ')"
        "Physical runs: $((@($measured | Where-Object { $_.Physical } | ForEach-Object { $_.Name })) -join '; ')"
        'Every coverable line of the merged set, with the runs that covered it:'
    )
    [IO.File]::WriteAllLines($reportPath, [string[]] (@($header) + @($body) + @('') + $summary))
    $summary | ForEach-Object { Write-Host $_ }
}
