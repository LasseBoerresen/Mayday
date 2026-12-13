#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for the build-wide ban on [ExcludeFromCodeCoverage] (Directory.Build.targets and BannedSymbols.txt, ADR 0018).
#
# Each case builds a scratch class library outside the repository that imports copies of the repository's two files,
# the way MSBuild imports them into every project of the solution. The attribute hides code from coverlet, so the
# compiler must refuse it under every name the compiler resolves to it.

BeforeAll {
    $script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path

    # Builds a scratch library holding the given C# files and returns its exit code and output.
    function Invoke-ScratchBuild([hashtable] $Files) {
        $root = Join-Path $TestDrive "ban-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $root | Out-Null
        # Copied only when present, so the attribute cases build (and these tests fail) before the ban exists.
        foreach ($file in 'Directory.Build.targets', 'BannedSymbols.txt') {
            $source = Join-Path $script:RepoRoot $file
            if (Test-Path $source) { Copy-Item -Path $source -Destination $root }
        }
        Set-Content -Path (Join-Path $root 'Scratch.csproj') -Value @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>
'@
        foreach ($name in $Files.Keys) { Set-Content -Path (Join-Path $root $name) -Value $Files[$name] }
        $ErrorActionPreference = 'Continue'
        $output = & dotnet build (Join-Path $root 'Scratch.csproj') --nologo 2>&1 | ForEach-Object { "$_" } | Out-String
        [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    }
}

Describe 'The [ExcludeFromCodeCoverage] ban' {
    It 'GivenTheAttributeByShortNameFullNameAndAlias_WhenBuilt_ThenEachFailsWithRS0030' {
        # Given: one file per way of naming the attribute
        $files = @{
            'ShortName.cs' = "using System.Diagnostics.CodeAnalysis;`n[ExcludeFromCodeCoverage] public class ShortName { }"
            'FullName.cs' = '[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] public class FullName { }'
            'Alias.cs' = "using Hidden = System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute;`n[Hidden] public class Alias { }"
        }

        # When
        $result = Invoke-ScratchBuild $files

        # Then: an error, not a warning, in every file
        $result.ExitCode | Should -Not -Be 0
        foreach ($name in $files.Keys) {
            $result.Output | Should -Match "$([regex]::Escape($name))\(\d+,\d+\): error RS0030"
        }
    }

    It 'GivenNoAttribute_WhenBuilt_ThenBuilds' {
        # When
        $result = Invoke-ScratchBuild @{ 'Plain.cs' = 'public class Plain { }' }

        # Then
        $result.ExitCode | Should -Be 0
    }
}
