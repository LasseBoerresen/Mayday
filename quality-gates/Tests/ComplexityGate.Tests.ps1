#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for quality-gates/complexity-gate.ps1.
#
# Each test builds a scratch C# project with the real `dotnet build`, because the behavior under test is what the
# CA1502 and S3776 analyzers report for the files in quality-gates/install. Names follow the repo's Given/When/Then convention.

BeforeAll {
    $script:Root = Join-Path $PSScriptRoot '..' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:Gate = Join-Path $script:Root 'complexity-gate.ps1'

    # A method with `$Ifs` independent ifs has cyclomatic complexity $Ifs + 1 and cognitive complexity $Ifs. One with a
    # switch of `$Cases` cases has cyclomatic complexity $Cases + 1 and cognitive complexity 1.
    function New-FixtureProject([int] $Ifs, [int] $Cases) {
        $dir = Join-Path $TestDrive "proj-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $dir | Out-Null
        Copy-Item (Join-Path $script:Root 'install\*') -Destination $dir -Force -Include '*', '.editorconfig'
        Set-Content -Path (Join-Path $dir 'Fixture.csproj') -Value @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Library</OutputType></PropertyGroup>
</Project>
'@
        $branches = if ($Cases) {
            "        switch (x)`n        {`n$((1..$Cases | ForEach-Object { "            case ${_}: y += $_; break;" }) -join "`n")`n        }"
        }
        else { (1..$Ifs | ForEach-Object { "        if (x == $_) { y += $_; }" }) -join "`n" }
        Set-Content -Path (Join-Path $dir 'Branchy.cs') -Value @"
public static class Branchy
{
    public static int Compute(int x)
    {
        var y = 0;
$branches
        return y;
    }
}
"@
        $dir
    }

    function Invoke-Gate([string] $ProjectRoot) {
        $ErrorActionPreference = 'Continue'
        $output = '' | & powershell -NoProfile -ExecutionPolicy Bypass -File $script:Gate -ProjectRoot $ProjectRoot 2>&1 | ForEach-Object { "$_" } | Out-String
        [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    }
}

Describe 'complexity-gate.ps1' {
    It 'GivenMethodAboveThreshold_WhenRun_ThenExitsTwoNamingTheMethod' {
        # Given
        $project = New-FixtureProject -Cases 12 # cyclomatic complexity 13

        # When
        $result = Invoke-Gate $project

        # Then
        $result.ExitCode | Should -Be 2
        $result.Output | Should -Match "Compute.*cyclomatic complexity of '13'"
    }

    It 'GivenMethodAtThreshold_WhenRun_ThenExitsZero' {
        # Given
        $project = New-FixtureProject -Cases 11 # cyclomatic complexity 12

        # When
        $result = Invoke-Gate $project

        # Then
        $result.ExitCode | Should -Be 0
    }

    It 'GivenMethodAboveTheCognitiveThreshold_WhenRun_ThenExitsTwoNamingTheLineAndComplexity' {
        # Given
        $project = New-FixtureProject -Ifs 11 # cognitive complexity 11, cyclomatic 12

        # When
        $result = Invoke-Gate $project

        # Then
        $result.ExitCode | Should -Be 2
        $result.Output | Should -Match 'Complexity gate failed'
        $result.Output | Should -Match 'Branchy\.cs\(3,\d+\).*Cognitive Complexity from 11 to the 10 allowed'
    }

    It 'GivenMethodAtTheCognitiveThreshold_WhenRun_ThenExitsZero' {
        # Given
        $project = New-FixtureProject -Ifs 10 # cognitive complexity 10

        # When
        $result = Invoke-Gate $project

        # Then
        $result.ExitCode | Should -Be 0
    }

    It 'GivenCodeThatBreaksOtherSonarRules_WhenWarningsAreErrors_ThenExitsZero' {
        # Given: S101 (type name) and S1135 (TODO comment) are on by default in the Sonar package
        $project = New-FixtureProject -Ifs 1
        Add-Content -Path (Join-Path $project 'Branchy.cs') -Value 'public class bad_name { } // TODO: rename'
        $csproj = Join-Path $project 'Fixture.csproj'
        (Get-Content $csproj -Raw) -replace '<OutputType>', '<TreatWarningsAsErrors>true</TreatWarningsAsErrors><OutputType>' | Set-Content $csproj

        # When
        $result = Invoke-Gate $project

        # Then
        $result.Output | Should -BeNullOrEmpty
        $result.ExitCode | Should -Be 0
    }

    It 'GivenCompileError_WhenRun_ThenExitsTwoReportingTheBuildFailure' {
        # Given
        $project = New-FixtureProject -Ifs 1
        Add-Content -Path (Join-Path $project 'Branchy.cs') -Value 'class Broken { int M() { return "text"; } }'

        # When
        $result = Invoke-Gate $project

        # Then
        $result.ExitCode | Should -Be 2
        $result.Output | Should -Match 'Build failed'
        $result.Output | Should -Match 'CS0029'
    }

    It 'GivenDotnetWritesANoticeToStderr_WhenTheBuildPasses_ThenExitsZero' {
        # Given: when several builds start at once, dotnet says on stderr that it falls back to an in-process build; a
        # fake dotnet first on the PATH does that and passes
        $project = New-FixtureProject -Ifs 1
        $bin = Join-Path $TestDrive "bin-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $bin | Out-Null
        Set-Content -Path (Join-Path $bin 'dotnet.cmd') -Value '@echo MSBuild server unavailable: could not connect to the server within the timeout window. Falling back to an in-process build. 1>&2', '@exit /b 0'
        $path = $env:PATH
        $env:PATH = "$bin;$path"

        # When
        try { $result = Invoke-Gate $project }
        finally { $env:PATH = $path }

        # Then: the exit code decides, not a line on stderr
        $result.ExitCode | Should -Be 0
    }
}
