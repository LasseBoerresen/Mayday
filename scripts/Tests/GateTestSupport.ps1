# Dot-sourced by the gate's tests (Gate, GatePhysical and GatePhysicalCoverage) in their BeforeAll: runs the gate
# against a scratch git repository through a wrapper script, with its build and test steps replaced by commands that
# append to a log, and fakes that list and run the robot's tests as a scenario says.

$script:Gate = Join-Path $PSScriptRoot '..\gate.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
. (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')

# Runs a wrapper script and returns its exit code and combined output: in this session, or with -InProcess in a
# child powershell.
function Invoke-Wrapper([string] $Body, [switch] $InProcess) {
    $wrapper = Join-Path $TestDrive "wrapper-$([guid]::NewGuid().ToString('N')).ps1"
    Set-Content -Path $wrapper -Value $Body
    if (-not $InProcess) { return Invoke-InSession $wrapper }
    # The gate runs Pester with ErrorActionPreference=Stop, which would turn the child's stderr into an exception.
    $ErrorActionPreference = 'Continue'
    $output = '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $wrapper 2>&1 | ForEach-Object { "$_" } | Out-String
    [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
}

# Runs the gate against $script:Repo. Build, Test and ScriptTest are script block bodies; LOG is replaced by the log path.
function Invoke-Gate(
    [string] $Configuration = 'Release',
    [string] $Build = 'param($c) Add-Content -Path ''LOG'' -Value "build $c"',
    [string] $Test = 'param($p, $c) Add-Content -Path ''LOG'' -Value "test $c"',
    [string] $ScriptTest = '',
    [string[]] $Projects = @('Only/OnlyTests.csproj'),
    [switch] $Force,
    [switch] $InProcess) {
    $forceArg = if ($Force) { '-Force' } else { '' }
    $projectsArg = ($Projects | ForEach-Object { "'$_'" }) -join ','
    $body = @"
& '$script:Gate' -RepoRoot '$script:Repo' -Configuration $Configuration $forceArg -TestProjects $projectsArg ``
    -BuildCommand { $Build } -TestCommand { $Test } -ScriptTestCommand { $ScriptTest }
exit `$LASTEXITCODE
"@.Replace('LOG', $script:Log)
    Invoke-Wrapper $body -InProcess:$InProcess
}

function Get-Steps { if (Test-Path $script:Log) { @(Get-Content $script:Log) } else { @() } }

# A scenario says what the fake test commands list and report, by filter. The fakes are scripts, so the gate's
# child process can call them; they log every run, so a test can see which filters ran and in which order.
$script:FakeList = Join-Path $TestDrive 'fake-list.ps1'
Set-Content -Path $script:FakeList -Value @'
param($Project, $Configuration, $Filter, $Scenario)
$scenarioData = Get-Content -Path $Scenario -Raw | ConvertFrom-Json
if ($scenarioData.listThrows -eq $Filter) { throw 'the listing broke' }
if ($scenarioData.listTogether) {
    # Every listing waits until all of them have started, which only happens when they run at the same time.
    Set-Content -Path "$Scenario.$([guid]::NewGuid().ToString('N')).started" -Value ''
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while (@(Get-ChildItem -Path "$Scenario.*.started").Count -lt $scenarioData.listTogether) {
        if ([DateTime]::UtcNow -gt $deadline) { exit 9 }
        Start-Sleep -Milliseconds 20
    }
}
$key = "$Project|$Filter"
$listed = if ($scenarioData.lists.PSObject.Properties.Name -contains $key) { $scenarioData.lists.$key } else { $scenarioData.lists.$Filter }
@($listed) | Where-Object { $_ }
$exit = $scenarioData.listExits.$Filter
if ($exit) { exit $exit }
'@
$script:FakeRun = Join-Path $TestDrive 'fake-run.ps1'
Set-Content -Path $script:FakeRun -Value @'
param($Project, $Configuration, $Filter, $ResultsFile, $Scenario, $Log, $Coverage)
Add-Content -Path $Log -Value "run $Filter coverage=$Coverage project=$Project file=$(Split-Path -Leaf $ResultsFile) robot=$env:MAYDAY_ROBOT_IS_CLEAR_TO_MOVE"
$results = @((Get-Content -Path $Scenario -Raw | ConvertFrom-Json).runs.$Filter) | Where-Object { $_ }
New-Item -ItemType Directory -Force -Path (Split-Path $ResultsFile) | Out-Null
$rows = $results | ForEach-Object { "<UnitTestResult testName=`"$($_.name)`" outcome=`"$($_.outcome)`" />" }
Set-Content -Path $ResultsFile -Value ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' +
    ($rows -join '') + '</Results></TestRun>')
$scenarioData = Get-Content -Path $Scenario -Raw | ConvertFrom-Json
if ($scenarioData.stderr) { cmd /c "echo [FAIL] $Filter 1>&2" }
$exit = $scenarioData.exits.$Filter
if ($exit) { exit $exit }
if ($results | Where-Object { $_.outcome -eq 'Failed' }) { exit 1 }
exit 0
'@

$script:HardwareFree = 'Quarantine!=true&Tier!=Physical&Tier!=Manual'
$script:QuarantinedHardwareFree = 'Quarantine=true&Tier!=Physical&Tier!=Manual'
$script:PhysicalList = 'Tier=Physical&Quarantine!=true'
$script:QuarantinedPhysicalList = 'Tier=Physical&Quarantine=true'

function New-Result([string] $Name, [string] $Outcome = 'Passed') { @{ name = $Name; outcome = $Outcome } }

# The robot's tests as they are today, all passing: one physical test, one quarantined physical theory that
# fails, one hardware-free test and one quarantined hardware-free test that fails.
function New-Scenario {
    @{
        lists = @{
            $script:PhysicalList = @('T.Bus.Moves')
            $script:QuarantinedPhysicalList = @('T.Leg.Transform(id: 0)', 'T.Leg.Transform(id: 1)')
        }
        runs = @{
            $script:HardwareFree = @(New-Result 'T.Unit.Adds')
            $script:QuarantinedHardwareFree = @(New-Result 'T.Unit.Broken' 'Failed')
            'FullyQualifiedName=T.Bus.Moves' = @(New-Result 'T.Bus.Moves')
            'FullyQualifiedName=T.Leg.Transform' = @(
                (New-Result 'T.Leg.Transform(id: 0)' 'Failed'), (New-Result 'T.Leg.Transform(id: 1)'))
        }
    }
}

function Invoke-PhysicalGate(
    $Scenario = (New-Scenario),
    [string] $ClearToMove = "'True'",
    [string] $Connected = '$global:LASTEXITCODE = 0',
    [string] $Ratchet = '$global:LASTEXITCODE = 0',
    [string] $Prelude = '',
    [string] $Redirect = '',
    [string[]] $Projects = @('Only/OnlyTests.csproj'),
    [string] $Coverage = 'param($r, $d, $runs) Add-Content -Path ''LOG'' -Value "coverage $($runs.Count) runs"',
    [string] $GateArguments = '',
    [string] $ScriptTest = 'Add-Content -Path ''LOG'' -Value "script tests"',
    [switch] $InProcess) {
    $scenarioFile = Join-Path $TestDrive "scenario-$([guid]::NewGuid().ToString('N')).json"
    $Scenario | ConvertTo-Json -Depth 5 | Set-Content -Path $scenarioFile
    $projectsArg = ($Projects | ForEach-Object { "'$_'" }) -join ','
    Invoke-Wrapper @"
$Prelude
& '$script:Gate' -RepoRoot '$script:Repo' -Physical $GateArguments -TestProjects $projectsArg ``
    -BuildCommand { param(`$c) Add-Content -Path '$script:Log' -Value "build `$c" } ``
    -ScriptTestCommand { $($ScriptTest.Replace('LOG', $script:Log)) } ``
    -RatchetCommand { $Ratchet } ``
    -ClearToMoveCommand { $ClearToMove } ``
    -ConnectedCommand { $Connected } ``
    -ListTestsCommand { param(`$p, `$c, `$f) & '$script:FakeList' `$p `$c `$f '$scenarioFile' } ``
    -TestRunCommand { param(`$p, `$c, `$f, `$r, `$cov) & '$script:FakeRun' `$p `$c `$f `$r '$scenarioFile' '$script:Log' `$cov } ``
    -CoverageCommand { $($Coverage.Replace('LOG', $script:Log)) } $Redirect
exit `$LASTEXITCODE
"@ -InProcess:$InProcess
}

function Get-Runs { Get-Steps | Where-Object { $_ -like 'run *' } | ForEach-Object { ($_ -split ' ')[1] } }
