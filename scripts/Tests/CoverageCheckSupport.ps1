# Dot-sourced by the tests of Invoke-CoverageCheck (CoverageBaseline and CoverageCheck) in their Describe's BeforeAll:
# dot-sources coverage.ps1, as gate.ps1 does, builds a scratch git repository once for the tests to copy, and
# replaces the merge-base's build and test runs with fakes that write the coverlet reports a scenario says.

$script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path
. (Join-Path $PSScriptRoot '..\coverage.ps1')
. (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')

$script:TestProject = 'GenericTests/GenericTests.csproj'
$script:RunName = "Hardware-free tests in $script:TestProject"

# A coverlet JSON report of Generic.dll for files under Root. Lines: repo-relative path -> @{ line = hits }.
function New-CoverletJson([string] $Root, [hashtable] $Lines) {
    $files = [ordered]@{}
    foreach ($path in $Lines.Keys) {
        $hits = [ordered]@{}
        foreach ($line in ($Lines[$path].Keys | Sort-Object)) { $hits["$line"] = $Lines[$path][$line] }
        $files["$($Root.TrimEnd('\'))\$($path.Replace('/', '\'))"] = @{ 'Generic.Text' = @{ 'M' = @{ Lines = $hits; Branches = @() } } }
    }
    @{ 'Generic.dll' = $files } | ConvertTo-Json -Depth 8
}

# Writes a report where coverlet does: in a GUID-named folder inside the run's results folder.
function Set-RunCoverage([string] $Root, [string] $Folder, [hashtable] $Lines) {
    $dir = Join-Path $Folder ([guid]::NewGuid().ToString())
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Set-Content -Path (Join-Path $dir 'coverage.json') -Value (New-CoverletJson $Root $Lines)
}

function Set-CoverletVersion([string] $Root, [string] $Version) {
    $obj = Join-Path $Root 'GenericTests/obj'
    New-Item -ItemType Directory -Force -Path $obj | Out-Null
    Set-Content -Path (Join-Path $obj 'project.assets.json') -Value (@{ libraries = @{ "coverlet.collector/$Version" = @{}; 'xunit/2.9.3' = @{} } } | ConvertTo-Json -Depth 4)
}

function Invoke-Git([string] $Root) {
    $ErrorActionPreference = 'Continue'
    git -C $Root -c user.name=t -c user.email=t@t @args 2>&1 | Out-Null
}

# A repository whose origin/master is one commit: Generic/Text.cs with 8 lines, its test project and the
# coverage tooling the baseline key hashes. The branch's coverlet resolves 6.0.4, as the merge-base's does.
function New-RatchetRepo {
    $root = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
    foreach ($dir in 'Generic', 'GenericTests', 'scripts', 'quality-gates') { New-Item -ItemType Directory -Force -Path (Join-Path $root $dir) | Out-Null }
    Copy-Item (Join-Path $script:RepoRoot 'coverage.runsettings') $root
    Copy-Item (Join-Path $script:RepoRoot 'scripts/coverage.ps1') (Join-Path $root 'scripts')
    Copy-Item (Join-Path $script:RepoRoot 'quality-gates/coverage-ratchet.ps1') (Join-Path $root 'quality-gates')
    Set-Content -Path (Join-Path $root '.gitignore') -Value 'obj/', 'bin/'
    Set-Content -Path (Join-Path $root 'Generic/Generic.csproj') -Value '<Project Sdk="Microsoft.NET.Sdk" />'
    Set-Content -Path (Join-Path $root 'Generic/Text.cs') -Value (1..8 | ForEach-Object { "    int Line$_ = $_;" })
    Set-Content -Path (Join-Path $root $script:TestProject) -Value @(
        '<Project Sdk="Microsoft.NET.Sdk">', '  <ItemGroup>'
        '    <PackageReference Include="coverlet.collector" Version="6.0.4" />'
        '  </ItemGroup>', '</Project>')
    Set-Content -Path (Join-Path $root 'Mayday.sln') -Value @'
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Generic", "Generic\Generic.csproj", "{5BA9A8F3-756D-4275-ACA5-70315632AA65}"
EndProject
Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "GenericTests", "GenericTests\GenericTests.csproj", "{41CB9BD3-280C-4B96-9517-0BC8EC123E91}"
EndProject
'@
    Invoke-Git $root init -q
    Invoke-Git $root config core.autocrlf false
    Invoke-Git $root add -A
    Invoke-Git $root commit -q -m base
    Invoke-Git $root update-ref refs/remotes/origin/master HEAD
    Set-CoverletVersion $root '6.0.4'
    $root
}

# The merge-base's fakes read and log through $global:Base: the build's exit code, the coverlet version the
# build resolves, the outcome of each test run in turn, and the coverage every passing run reports.
function Reset-Base {
    $global:Base = @{
        BuildExit = 0; Coverlet = '6.0.4'; Outcomes = (New-Object System.Collections.Queue); Log = (New-Object System.Collections.Generic.List[string])
        Coverage = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0 } }
    }
}
$script:BaseBuild = {
    param($Root, $Configuration)
    $global:Base.Log.Add("build $Configuration")
    New-Item -ItemType Directory -Force -Path (Join-Path $Root 'GenericTests/obj') | Out-Null
    Set-Content -Path (Join-Path $Root 'GenericTests/obj/project.assets.json') -Value (@{ libraries = @{ "coverlet.collector/$($global:Base.Coverlet)" = @{} } } | ConvertTo-Json)
    $global:LASTEXITCODE = $global:Base.BuildExit
}
$script:BaseTestRun = {
    param($Root, $Project, $Configuration, $Filter, $ResultsFile, $Settings)
    $global:Base.Log.Add("test $Project $Filter settings=$(Split-Path -Leaf $Settings)")
    $outcome = if ($global:Base.Outcomes.Count) { $global:Base.Outcomes.Dequeue() } else { 'Passed' }
    New-Item -ItemType Directory -Force -Path (Split-Path $ResultsFile) | Out-Null
    Set-Content -Path $ResultsFile -Value ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' +
        "<UnitTestResult testName=`"T.Unit.Flaky`" outcome=`"$outcome`" /></Results></TestRun>")
    $dir = Join-Path (Split-Path $ResultsFile) ([guid]::NewGuid().ToString())
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Set-Content -Path (Join-Path $dir 'coverage.json') -Value (New-CoverletJson $Root $global:Base.Coverage)
    $global:LASTEXITCODE = if ($outcome -eq 'Passed') { 0 } else { 1 }
}

# Runs the check on Root's branch, whose one hardware-free run reports Lines. Returns its exit code and output.
function Invoke-Check([string] $Root, [hashtable] $Lines, [string] $Mode = 'Report', [string] $Sdk = '11.0.100') {
    $results = Join-Path $TestDrive "results-$([guid]::NewGuid().ToString('N'))"
    $folder = Join-Path $results 'run-0'
    Set-RunCoverage $Root $folder $Lines
    $runs = @([pscustomobject]@{ Name = $script:RunName; Project = $script:TestProject; Physical = $false; Quarantined = $false; Folder = $folder })
    $global:LASTEXITCODE = 0
    $output = @(Invoke-CoverageCheck -RepoRoot $Root -ResultsDir $results -Runs $runs -Mode $Mode `
        -SdkVersionCommand ([scriptblock]::Create("'$Sdk'")) -BaselineBuildCommand $script:BaseBuild `
        -BaselineTestRunCommand $script:BaseTestRun 6>&1 | ForEach-Object { "$_" })
    [pscustomobject]@{ ExitCode = $global:LASTEXITCODE; Output = $output -join "`n"; Report = (Get-Content -Raw (Join-Path $results 'coverage/report.txt')) }
}

function Get-CacheEntries([string] $Root) { @(Get-ChildItem -Path (Join-Path $Root '.git/coverage-baseline') -Filter '*.json' -ErrorAction SilentlyContinue) }

function Get-Worktrees([string] $Root) { @(git -C $Root worktree list --porcelain | Where-Object { $_ -like 'worktree *' }) }

$script:RatchetRepo = New-RatchetRepo

# The branch's coverage when it changes nothing: the same as the merge-base's.
$script:Same = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 1; 5 = 1; 6 = 0 } }
# Line 4 lost its test.
$script:Dropped = @{ 'Generic/Text.cs' = @{ 3 = 1; 4 = 0; 5 = 1; 6 = 0 } }
