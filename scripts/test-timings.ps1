# Test run times for the gates (MAY-163), dot-sourced by gate.ps1.
#
# The gate appends one record per step and per test project, and one per test that took at least 0.1 s, to a history
# shared by every worktree (<git common dir>/gate-timings). Write-TimingDashboard turns the history into one HTML page
# with a chart per gate over time and the slowest tests of the latest run, so the owner and agents can see where the
# time goes and whether it grows.

# Tests faster than this are left out of the history: they are most of the tests and little of the time.
$SlowTestThreshold = [TimeSpan]::FromSeconds(0.1)
# The history keeps the newest lines up to this many, so reading it and drawing the dashboard stay fast.
$TimingHistoryMaxLines = 20000

<#
.SYNOPSIS
    The folder that holds the timing history and dashboard: gate-timings under the git common dir, shared by worktrees.
#>
function Get-TimingDir([string] $RepoRoot) {
    $commonDir = git -C $RepoRoot rev-parse --path-format=absolute --git-common-dir
    Join-Path $commonDir 'gate-timings'
}

<#
.SYNOPSIS
    The gate's name for people: pre-push gate with -Physical, turn-end gate without (the Claude Code Stop hook's).
#>
function Get-GateName([bool] $Physical) {
    if ($Physical) { 'pre-push gate' } else { 'turn-end gate' }
}

<#
.SYNOPSIS
    Appends records to the history file in Dir, one JSON object per line. Each record gets the run's id, time, gate
    and configuration.
.PARAMETER Records
    Objects with Kind (step, project, test), Name, Seconds and Passed.
.PARAMETER MaxLines
    When the history grows past this many lines, only the newest half is kept.
#>
function Add-TimingRecords {
    param(
        [Parameter(Mandatory)] [string] $Dir,
        [Parameter(Mandatory)] [string] $RunId,
        [Parameter(Mandatory)] [string] $Gate,
        [Parameter(Mandatory)] [string] $Configuration,
        [object[]] $Records,
        [int] $MaxLines = $TimingHistoryMaxLines
    )
    if (-not $Records) { return }
    New-Item -ItemType Directory -Force -Path $Dir | Out-Null
    $lines = foreach ($record in $Records) {
        [pscustomobject]@{
            Run = $RunId; Gate = $Gate; Configuration = $Configuration; Kind = $record.Kind; Name = $record.Name
            Seconds = [Math]::Round([double] $record.Seconds, 3); Passed = [bool] $record.Passed
        } | ConvertTo-Json -Compress
    }
    # One call per run keeps its lines together when several worktrees append. There is no lock: a run appended while
    # another worktree trims may be lost, which a chart of times can bear.
    $path = Join-Path $Dir 'history.jsonl'
    [IO.File]::AppendAllText($path, (($lines -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
    $all = [IO.File]::ReadAllLines($path)
    if ($all.Count -gt $MaxLines) {
        $keep = $all[($all.Count - [int]($MaxLines / 2))..($all.Count - 1)]
        [IO.File]::WriteAllLines($path, $keep, [Text.UTF8Encoding]::new($false))
    }
}

<#
.SYNOPSIS
    Reads the history file in Dir; a line that does not parse (a write cut short) is skipped.
#>
function Read-TimingHistory([string] $Dir) {
    $path = Join-Path $Dir 'history.jsonl'
    if (-not (Test-Path -LiteralPath $path)) { return @() }
    $lines = @([IO.File]::ReadAllLines($path) | Where-Object { $_.Trim() })
    if (-not $lines) { return @() }
    # One parse of the whole file is much faster than one per line under Windows PowerShell; per line only when a line
    # is broken.
    try { return @("[$($lines -join ',')]" | ConvertFrom-Json) | ForEach-Object { $_ } }
    catch { }
    foreach ($line in $lines) {
        try { $line | ConvertFrom-Json } catch { }
    }
}

<#
.SYNOPSIS
    The tests in a TRX file that took at least $SlowTestThreshold, as { Kind = test; Name; Seconds; Passed }.
    Name is the test's name prefixed with the TRX file's name, which the gate gives the test project's name.
#>
function Read-TrxSlowTests([string] $Path) {
    $project = [IO.Path]::GetFileNameWithoutExtension($Path) -replace '-run-\d+$', ''
    $results = @(([xml](Get-Content -LiteralPath $Path -Raw)).TestRun.Results.UnitTestResult | Where-Object { $_ })
    foreach ($result in $results) {
        if (-not $result.duration) { continue }
        $duration = [TimeSpan]::Parse($result.duration)
        if ($duration -lt $SlowTestThreshold) { continue }
        [pscustomobject]@{
            Kind = 'test'; Name = "$project/$($result.testName)"; Seconds = $duration.TotalSeconds
            Passed = $result.outcome -eq 'Passed'
        }
    }
}

<#
.SYNOPSIS
    The Pester tests in the file pester-parallel.ps1 -TestTimesPath wrote that took at least $SlowTestThreshold, as
    { Kind = test; Name; Seconds; Passed }, named Pester/<file>/<test path>. Nothing when there is no such file.
#>
function Read-PesterSlowTests([string] $Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    foreach ($test in (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json)) {
        if ($test.Seconds -lt $SlowTestThreshold.TotalSeconds) { continue }
        [pscustomobject]@{
            Kind = 'test'; Name = "Pester/$(Split-Path -Leaf $test.File)/$($test.Test)"; Seconds = $test.Seconds
            Passed = $test.Passed
        }
    }
}

<#
.SYNOPSIS
    The slowest Fraction of the given tests (at least one when any is given), slowest first.
#>
function Select-SlowestTests([object[]] $Tests, [double] $Fraction = 0.05) {
    if (-not $Tests) { return @() }
    $count = [Math]::Max(1, [int][Math]::Ceiling($Tests.Count * $Fraction))
    @($Tests | Sort-Object -Property Seconds -Descending | Select-Object -First $count)
}

function ConvertTo-HtmlText([string] $Text) { [Net.WebUtility]::HtmlEncode($Text) }

# One SVG line chart: a line per series over the runs, each point titled with its run and time, so hovering shows it.
function New-TimingChart {
    param([string] $Title, [object[]] $Runs, [hashtable] $Series)
    $width = 900; $height = 260; $left = 50; $bottom = 30; $top = 10
    $max = 1.0
    foreach ($values in $Series.Values) { foreach ($v in $values) { if ($null -ne $v -and $v -gt $max) { $max = $v } } }
    $n = [Math]::Max(1, $Runs.Count - 1)
    $x = { param($i) $left + ($width - $left - 10) * $i / $n }
    $y = { param($v) $top + ($height - $top - $bottom) * (1 - $v / $max) }
    $colors = '#2a6fdb', '#d9480f', '#2b8a3e', '#862e9c', '#c92a2a', '#e67700', '#0b7285', '#5c940d', '#495057', '#a61e4d'
    $svg = [Text.StringBuilder]::new()
    [void] $svg.Append("<h3>$(ConvertTo-HtmlText $Title)</h3><svg viewBox='0 0 $width $height' width='100%' style='max-width:${width}px'>")
    foreach ($tick in 0..4) {
        $v = $max * $tick / 4; $ty = & $y $v
        [void] $svg.Append("<line x1='$left' x2='$($width - 10)' y1='$ty' y2='$ty' stroke='#ddd'/>")
        [void] $svg.Append("<text x='$($left - 5)' y='$($ty + 4)' text-anchor='end' font-size='11'>$([Math]::Round($v, 1)) s</text>")
    }
    $legend = [Text.StringBuilder]::new()
    $c = 0
    foreach ($name in ($Series.Keys | Sort-Object)) {
        $color = $colors[$c % $colors.Count]; $c++
        $values = $Series[$name]
        $points = for ($i = 0; $i -lt $Runs.Count; $i++) { if ($null -ne $values[$i]) { "$(& $x $i),$(& $y $values[$i])" } }
        if ($points) { [void] $svg.Append("<polyline fill='none' stroke='$color' stroke-width='2' points='$($points -join ' ')'/>") }
        for ($i = 0; $i -lt $Runs.Count; $i++) {
            if ($null -eq $values[$i]) { continue }
            $label = ConvertTo-HtmlText "$name, $($Runs[$i]): $([Math]::Round($values[$i], 1)) s"
            [void] $svg.Append("<circle cx='$(& $x $i)' cy='$(& $y $values[$i])' r='3' fill='$color'><title>$label</title></circle>")
        }
        [void] $legend.Append("<span style='color:$color'>&#9632;</span> $(ConvertTo-HtmlText $name) &nbsp; ")
    }
    [void] $svg.Append('</svg>')
    "$svg<div class='legend'>$legend</div>"
}

<#
.SYNOPSIS
    Writes dashboard.html in Dir from the history there and returns its path.
.DESCRIPTION
    Per gate (turn-end, pre-push): a chart of each step's time over the last MaxRuns runs, a chart of each test
    project's time, and a table of the slowest 5% of the latest run's slow tests (those over 0.1 s), with how many
    tests that run recorded.
#>
function Write-TimingDashboard {
    param([Parameter(Mandatory)] [string] $Dir, [int] $MaxRuns = 60)
    $history = @(Read-TimingHistory $Dir)
    $body = [Text.StringBuilder]::new()
    foreach ($gate in @($history | ForEach-Object Gate | Sort-Object -Unique)) {
        $gateRecords = @($history | Where-Object Gate -eq $gate)
        $runIds = @($gateRecords | ForEach-Object Run | Select-Object -Unique | Select-Object -Last $MaxRuns)
        [void] $body.Append("<h2>$(ConvertTo-HtmlText $gate)</h2>")
        foreach ($kind in 'step', 'project') {
            $records = @($gateRecords | Where-Object { $_.Kind -eq $kind -and $runIds -contains $_.Run })
            if (-not $records) { continue }
            # Looked up by run and name: filtering all records for every point took over a second more on a full history.
            $secondsOf = @{}
            foreach ($record in $records) { $secondsOf["$($record.Run)|$($record.Name)"] = [double] $record.Seconds }
            $series = @{}
            foreach ($name in @($records | ForEach-Object Name | Sort-Object -Unique)) {
                $series[$name] = @(foreach ($run in $runIds) { $secondsOf["$run|$name"] })
            }
            $title = if ($kind -eq 'step') { 'Steps' } else { 'Test projects' }
            [void] $body.Append((New-TimingChart -Title $title -Runs $runIds -Series $series))
        }
        $lastRun = $runIds[-1]
        $tests = @($gateRecords | Where-Object { $_.Kind -eq 'test' -and $_.Run -eq $lastRun })
        if ($tests) {
            $slowest = Select-SlowestTests $tests
            [void] $body.Append("<h3>Slowest 5% of the $($tests.Count) tests over 0.1 s in run $(ConvertTo-HtmlText $lastRun)</h3><table><tr><th>s</th><th>Test</th></tr>")
            foreach ($test in $slowest) {
                [void] $body.Append("<tr><td>$([Math]::Round([double] $test.Seconds, 2))</td><td>$(ConvertTo-HtmlText $test.Name)</td></tr>")
            }
            [void] $body.Append('</table>')
        }
    }
    if (-not $history) { [void] $body.Append('<p>No gate run recorded yet.</p>') }
    $html = "<!DOCTYPE html><html><head><meta charset='utf-8'><title>Gate test times</title><style>" +
        'body{font-family:Segoe UI,sans-serif;margin:24px;color:#222}table{border-collapse:collapse;font-size:13px}' +
        'td,th{border-bottom:1px solid #eee;padding:2px 8px;text-align:left}.legend{font-size:12px;margin:4px 0 16px}' +
        "</style></head><body><h1>Gate test times</h1><p>Hover a point for its run and time. Written $(Get-Date -Format 'yyyy-MM-dd HH:mm').</p>$body</body></html>"
    New-Item -ItemType Directory -Force -Path $Dir | Out-Null
    $path = Join-Path $Dir 'dashboard.html'
    [IO.File]::WriteAllText($path, $html, [Text.UTF8Encoding]::new($false))
    $path
}
