<#
.SYNOPSIS
    Runs Pester test files in parallel processes and fails when any test fails, naming it.

.DESCRIPTION
    Finds every *.Tests.ps1 file under -Path and runs them with Invoke-Pester in -Workers powershell processes at once,
    each taking the next file not yet taken until none is left, largest file first. The processes run from the current
    location, inherit this one's environment variables, have a console of their own and an empty standard input, and run under
    ErrorActionPreference=Stop, the preference of the gate that runs them. As each file finishes, its name, how long it
    took and its Pester output are printed. Then a summary line gives the files, tests and failures, followed by every
    failed test, and every block or file that failed to run, with its file.

    Exits 1 when a test fails, when a file fails to run (a syntax error, a failing BeforeAll, a crashed process), when
    no test file is found or when Pester 5+ is not installed; 0 otherwise.

.PARAMETER Path
    The folders (or files) whose *.Tests.ps1 files run.

.PARAMETER Workers
    How many processes run files at once. Defaults to the number of logical processors.

.PARAMETER TestTimesPath
    A file to write every test's time to, as a JSON array of { File, Test, Seconds, Passed }. Not written by default.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string[]] $Path,
    [int] $Workers = [Environment]::ProcessorCount,
    [string] $TestTimesPath
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Module -ListAvailable -Name Pester | Where-Object { $_.Version -ge [version] '5.0' })) {
    Write-Host 'Pester 5+ is required: Install-Module Pester -MinimumVersion 5.0 -Scope CurrentUser'
    exit 1
}

# Largest first, as a guess at the longest: a long file taken last would make the whole run wait for it.
$files = @(Get-ChildItem -Path $Path -Recurse -File -Filter '*.Tests.ps1' | Sort-Object Length -Descending)
if ($files.Count -eq 0) {
    Write-Host "No *.Tests.ps1 file found under $($Path -join ', ')."
    exit 1
}

$location = (Get-Location).ProviderPath
$resultsDir = Join-Path ([IO.Path]::GetTempPath()) "pester-parallel-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $resultsDir | Out-Null
Set-Content -LiteralPath (Join-Path $resultsDir 'files.txt') -Value ($files | ForEach-Object { $_.FullName })

# A worker takes file <i> by creating <i>.claim, which fails when another worker took it first, and writes its output
# to <i>.txt and what failed to <i>.json. One Pester import serves every file the worker runs.
$worker = Join-Path $resultsDir 'worker.ps1'
Set-Content -LiteralPath $worker -Value @'
param([string] $ResultsDir, [string] $Location)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-Location -LiteralPath $Location
Import-Module Pester -MinimumVersion 5.0
$files = @(Get-Content -LiteralPath (Join-Path $ResultsDir 'files.txt'))
for ($i = 0; $i -lt $files.Count; $i++) {
    try { [IO.File]::Open((Join-Path $ResultsDir "$i.claim"), 'CreateNew').Dispose() } catch { continue }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $configuration = New-PesterConfiguration
    $configuration.Run.Path = $files[$i]
    $configuration.Run.PassThru = $true
    $configuration.Output.Verbosity = 'Minimal'
    # Plain text: the gate's output is read by people and by Claude, not by a terminal. Pester 5.5+ has the setting.
    if ($configuration.Output.PSObject.Properties['RenderMode']) { $configuration.Output.RenderMode = 'Plaintext' }
    $text = [Text.StringBuilder]::new()
    $result = $null
    Invoke-Pester -Configuration $configuration *>&1 | ForEach-Object {
        if ($_ -is [Pester.Run]) { $result = $_ }
        elseif ($_ -is [Management.Automation.InformationRecord] -and $_.MessageData.NoNewLine) { [void]$text.Append("$_") }
        else { [void]$text.AppendLine("$_") }
    }
    Set-Content -LiteralPath (Join-Path $ResultsDir "$i.txt") -Value $text.ToString()
    # Renamed into place, so the runner, which reads the file as soon as it exists, never finds it half written.
    $json = Join-Path $ResultsDir "$i.json"
    @{
        Seconds = $watch.Elapsed.TotalSeconds
        Total = $result.TotalCount
        Tests = @($result.Failed | ForEach-Object { $_.ExpandedPath })
        Blocks = @($result.FailedBlocks | ForEach-Object { $_.ExpandedPath })
        Containers = @($result.FailedContainers | ForEach-Object { "$($_.Item)" })
        Result = $result.Result
        Times = @($result.Tests | ForEach-Object {
            @{ Test = $_.ExpandedPath; Seconds = $_.Duration.TotalSeconds; Passed = $_.Result -eq 'Passed' }
        })
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$json.tmp"
    Move-Item -LiteralPath "$json.tmp" -Destination $json
}
'@

function Get-RelativePath([string] $FullName) {
    if ($FullName.StartsWith($location, [StringComparison]::OrdinalIgnoreCase)) {
        return $FullName.Substring($location.Length).TrimStart('\', '/').Replace('\', '/')
    }
    $FullName
}

$watch = [Diagnostics.Stopwatch]::StartNew()
$processes = @(1..[Math]::Max(1, [Math]::Min($Workers, $files.Count)) | ForEach-Object {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = 'powershell'
    $info.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$worker`" -ResultsDir `"$resultsDir`" -Location `"$location`""
    $info.UseShellExecute = $false
    # A console of its own, without a window: dotnet switches its console to UTF-8 while it runs, and in a shared one
    # that garbles what a test in another process is writing to a script's standard input just then.
    $info.CreateNoWindow = $true
    # Read by no one: a test that reads standard input finds it empty instead of waiting for a console.
    $info.RedirectStandardInput = $true
    $process = [Diagnostics.Process]::Start($info)
    $process.StandardInput.Close()
    $process
})

$finished = [Collections.Generic.List[object]]::new()
$printed = @{}
try {
    while ($true) {
        $running = @($processes | Where-Object { -not $_.HasExited }).Count
        for ($i = 0; $i -lt $files.Count; $i++) {
            $json = Join-Path $resultsDir "$i.json"
            if ($printed[$i] -or -not (Test-Path -LiteralPath $json)) { continue }
            $printed[$i] = $true
            $result = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
            $name = Get-RelativePath $files[$i].FullName
            Write-Host ('-- {0} ({1:N1} s)' -f $name, $result.Seconds)
            Write-Host (Get-Content -LiteralPath (Join-Path $resultsDir "$i.txt") -Raw).TrimEnd()
            $finished.Add([pscustomobject]@{ Name = $name; Result = $result })
        }
        if ($running -eq 0) { break }
        Start-Sleep -Milliseconds 50
    }
}
finally {
    foreach ($process in $processes) {
        if (-not $process.HasExited) { $process.Kill() }
        $process.Dispose()
    }
    Remove-Item -LiteralPath $resultsDir -Recurse -Force -ErrorAction SilentlyContinue
}

if ($TestTimesPath) {
    $times = @(foreach ($file in $finished) {
        foreach ($test in $file.Result.Times) {
            [pscustomobject]@{ File = $file.Name; Test = $test.Test; Seconds = $test.Seconds; Passed = $test.Passed }
        }
    })
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $TestTimesPath) | Out-Null
    [IO.File]::WriteAllText($TestTimesPath, (ConvertTo-Json -InputObject $times), [Text.UTF8Encoding]::new($false))
}

$problems = @(
    for ($i = 0; $i -lt $files.Count; $i++) {
        if (-not $printed[$i]) { "$(Get-RelativePath $files[$i].FullName): did not run to the end" }
    }
    foreach ($file in $finished) {
        $result = $file.Result
        foreach ($test in $result.Tests) { "FAILED $($file.Name): $test" }
        foreach ($block in $result.Blocks) { "FAILED $($file.Name): $block (a block that failed to run)" }
        foreach ($container in $result.Containers) { "FAILED $($file.Name): failed to run $(Get-RelativePath $container)" }
        if ($result.Result -ne 'Passed' -and -not ($result.Tests -or $result.Blocks -or $result.Containers)) {
            "FAILED $($file.Name): Pester reported $($result.Result)"
        }
    }
)

$total = ($finished | ForEach-Object { [int] $_.Result.Total } | Measure-Object -Sum).Sum
$failedTests = @($finished | ForEach-Object { $_.Result.Tests } | Where-Object { $_ }).Count
Write-Host ('== Pester: {0} files, {1} tests, {2} failed, in {3:N1} s' -f $files.Count, $total, $failedTests, $watch.Elapsed.TotalSeconds)
if ($problems) {
    $problems | ForEach-Object { Write-Host "   $_" }
    exit 1
}
exit 0
