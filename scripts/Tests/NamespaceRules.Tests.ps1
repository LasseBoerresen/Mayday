#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Checks that Mayday/Mayday is wired so a forbidden namespace dependency fails its build (ADR 0016): the NsDepCop
# analyzer is referenced, warnings are errors in both configurations, and config.nsdepcop is enabled and denies the
# directions the former projects could not reference. Any of these breaking would turn the check off while the gate
# still passes. Names follow the repo's Given/When/Then convention.

BeforeAll {
    $script:RepoRoot = Join-Path $PSScriptRoot '..\..' | Resolve-Path | Select-Object -ExpandProperty Path
    $script:Project = Join-Path $script:RepoRoot 'Mayday/Mayday/Mayday.csproj'
    # NsDepCop reads the config file of this name beside the project file.
    $script:Config = Join-Path $script:RepoRoot 'Mayday/Mayday/config.nsdepcop'
}

Describe 'Mayday namespace rules' {
    BeforeAll {
        # dotnet writes notices to stderr, such as that it falls back to an in-process build when several builds start at
        # once. Under the gate's Stop preference one would fail a test whose command succeeded; the exit code decides.
        $ErrorActionPreference = 'Continue'
    }

    It 'GivenMaydayProject_WhenItsPackagesAreEvaluated_ThenReferencesNsDepCopWithItsAnalyzers' {
        # When
        $packages = (dotnet msbuild $script:Project -nologo -getItem:PackageReference | ConvertFrom-Json).Items.PackageReference
        $nsDepCop = @($packages | Where-Object Identity -EQ 'NsDepCop')

        # Then: excluding the analyzers asset, or including only other assets, would drop the check.
        $LASTEXITCODE | Should -Be 0
        $nsDepCop.Count | Should -Be 1
        "$($nsDepCop[0].ExcludeAssets)" | Should -Not -Match '(?i)\b(analyzers|all)\b'
        if ($nsDepCop[0].IncludeAssets) { $nsDepCop[0].IncludeAssets | Should -Match '(?i)\b(analyzers|all)\b' }
    }

    It 'GivenMaydayProject_When<Configuration>IsEvaluated_ThenNsDepCopWarningsAreErrors' -ForEach @(
        @{ Configuration = 'Debug' }, @{ Configuration = 'Release' }
    ) {
        # When: NsDepCop reports a violation as a warning, so only this makes it fail the build.
        $properties = (dotnet msbuild $script:Project -nologo "-property:Configuration=$Configuration" `
            -getProperty:TreatWarningsAsErrors -getProperty:NoWarn -getProperty:WarningsNotAsErrors |
            ConvertFrom-Json).Properties

        # Then
        $LASTEXITCODE | Should -Be 0
        $properties.TreatWarningsAsErrors | Should -Be 'true'
        $properties.NoWarn | Should -Not -Match '(?i)NSDEPCOP'
        $properties.WarningsNotAsErrors | Should -Not -Match '(?i)NSDEPCOP'
    }

    It 'GivenConfig_WhenRead_ThenItIsEnabledAndReportsAtLeastWarnings' {
        # When
        $root = ([xml](Get-Content -Path $script:Config -Raw)).NsDepCopConfig

        # Then
        $root | Should -Not -BeNullOrEmpty
        $root.IsEnabled | Should -Not -Be 'false'
        if ($root.CodeIssueKind) { $root.CodeIssueKind | Should -BeIn @('Warning', 'Error') }
    }

    It 'GivenConfig_WhenItsRulesAreRead_ThenItDeniesExactlyTheDirectionsTheFormerProjectsForbade' {
        # Given
        $expected = @(
            'Mayday.Domain.* -> Mayday', 'Mayday.Domain.* -> Mayday.Behaviors.*', 'Mayday.Domain.* -> Mayday.DataAccess.*',
            'Mayday.Domain.* -> Mayday.Robots.*', 'Mayday.Domain.* -> Dynamixel.*',
            'Mayday.Behaviors.* -> Mayday', 'Mayday.Behaviors.* -> Mayday.DataAccess.*', 'Mayday.Behaviors.* -> Mayday.Robots.*',
            'Mayday.Behaviors.* -> Dynamixel.*',
            'Mayday.DataAccess.* -> Mayday', 'Mayday.DataAccess.* -> Mayday.Behaviors.*', 'Mayday.DataAccess.* -> Mayday.Robots.*',
            'Mayday.Robots.* -> Mayday'
        )

        # When
        $root = ([xml](Get-Content -Path $script:Config -Raw)).NsDepCopConfig
        $denied = @($root.Disallowed | ForEach-Object { "$($_.From) -> $($_.To)" })
        $allowed = @($root.Allowed | ForEach-Object { "$($_.From) -> $($_.To)" })

        # Then
        $allowed | Should -Be @('* -> *')
        $denied | Sort-Object | Should -Be ($expected | Sort-Object)
    }
}
