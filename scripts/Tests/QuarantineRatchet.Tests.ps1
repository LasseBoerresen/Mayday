#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for scripts/quarantine-ratchet.ps1.
#
# The rules (scripts/quarantine-rules.ps1) are checked with in-memory files: the test files at the merge-base and on
# the branch, which each test changes. A few tests run the ratchet itself against master in a copy of a scratch git
# repository whose master holds a small test file, after committing a change on a feature branch: in this session
# (ScriptTestSupport.ps1), two in a child PowerShell, as the gate runs it. Names follow the repo's Given/When/Then
# convention.

BeforeAll {
    $script:Ratchet = Join-Path $PSScriptRoot '..\quarantine-ratchet.ps1' | Resolve-Path | Select-Object -ExpandProperty Path
    . (Join-Path $PSScriptRoot 'ScriptTestSupport.ps1')
    . (Join-Path $PSScriptRoot '..\quarantine-rules.ps1')

    $script:MasterTests = @'
using Xunit;

namespace Test.Unit;

[TestSubject(typeof(Leg))]
public class LegTests(ITestOutputHelper output)
{
    [Fact]
    public void GivenLeg_WhenMove_ThenMoves()
    {
        // Given
        var leg = new Leg();
    }

    [Fact]
    [Quarantine("Assertion mismatch, known (MAY-1).")]
    void GivenLeg_WhenTurn_ThenTurns()
    {
    }
}
'@

    function Set-TestFile([string] $Content, [string] $Path = 'Test/Unit/LegTests.cs') {
        $full = Join-Path $script:Repo $Path
        New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
        Set-Content -Path $full -Value $Content
    }

    # git warns on stderr, about line endings for one; run inside the gate with redirected streams, that line would be
    # a terminating error under the gate's Stop preference.
    function Save-Commit {
        $ErrorActionPreference = 'Continue'
        git -C $script:Repo add -A
        git -C $script:Repo commit -q -m change
    }

    # Runs the ratchet against master: in this session, or with -InProcess in a child powershell.
    function Invoke-Ratchet([switch] $InProcess) {
        if (-not $InProcess) { return Invoke-InSession $script:Ratchet @{ RepoRoot = $script:Repo; Upstream = 'master' } }
        $ErrorActionPreference = 'Continue'
        $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $script:Ratchet -RepoRoot $script:Repo -Upstream master 2>&1 |
            ForEach-Object { "$_" } | Out-String
        [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    }

    # The test files at the merge-base and on the branch, each path mapped to its text, for the rules.
    function Copy-Files([System.Collections.IDictionary] $Files) {
        $copy = [ordered]@{}
        foreach ($path in $Files.Keys) { $copy[$path] = $Files[$path] }
        $copy
    }

    function Set-BranchFile([string] $Content, [string] $Path = 'Test/Unit/LegTests.cs') { $script:Branch[$Path] = $Content }

    # The rules' violations from the merge-base's files to the branch's, compared with master, as the ratchet reads
    # them from git: a file as its lines.
    function Get-Violations {
        $read = {
            param($Files)
            $lines = [ordered]@{}
            foreach ($path in $Files.Keys) { $lines[$path] = $Files[$path] -split '\r?\n' }
            Read-TestFiles $lines
        }
        @(Get-QuarantineViolations (& $read $script:Master) (& $read $script:Branch) 'master')
    }
}

Describe 'quarantine-ratchet.ps1' {
    BeforeAll {
        # Built once; each test works on a copy.
        $script:Repo = Join-Path $TestDrive 'fixture'
        New-Item -ItemType Directory -Path $script:Repo | Out-Null
        git -C $script:Repo init -q -b master
        git -C $script:Repo config user.email 'test@example.com'
        git -C $script:Repo config user.name 'Test'
        Set-TestFile $script:MasterTests
        Save-Commit
        git -C $script:Repo checkout -q -b feature
        $script:Fixture = $script:Repo
    }

    BeforeEach {
        $script:Repo = Copy-Fixture $script:Fixture (Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))")
    }

    It 'GivenBranchChangesNoMarks_WhenChecked_ThenHolds' {
        # Given
        Set-TestFile ($script:MasterTests -replace 'var leg = new Leg\(\);', 'var leg = new Leg(1);')
        Save-Commit

        # When: in its own process, as the gate runs it
        $result = Invoke-Ratchet -InProcess

        # Then
        $result.ExitCode | Should -Be 0
        $result.Output | Should -Match 'ratchet holds'
    }

    It 'GivenExistingTestGainsQuarantine_WhenChecked_ThenFailsNamingIt' {
        # Given
        Set-TestFile ($script:MasterTests -replace '(\[Fact\]\r?\n    public void GivenLeg_WhenMove)', "[Quarantine(`"Broken (MAY-2).`")]`n    `$1")
        Save-Commit

        # When: in its own process, as the gate runs it
        $result = Invoke-Ratchet -InProcess

        # Then: even a reason with an issue does not let an existing test into quarantine
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master and is now quarantined'
    }

    It 'GivenExistingTestInAGatedTestProjectGainsQuarantine_WhenChecked_ThenFailsNamingIt' {
        # Given: a second test project, from the gated list, with a test on master
        Set-TestFile ($script:MasterTests -replace 'namespace Test.Unit;', 'namespace GenericTests.Unit;') 'GenericTests/Unit/LegTests.cs'
        Save-Commit
        git -C $script:Repo checkout -q master
        git -C $script:Repo merge -q --ff-only feature
        git -C $script:Repo checkout -q feature
        $quarantined = $script:MasterTests -replace 'namespace Test.Unit;', 'namespace GenericTests.Unit;' `
            -replace '(\[Fact\]\s+public void GivenLeg_WhenMove)', "[Fact]`n    [Quarantine(`"Flaky (MAY-2).`")]`n    public void GivenLeg_WhenMove"
        Set-TestFile $quarantined 'GenericTests/Unit/LegTests.cs'
        Save-Commit

        # When
        $result = Invoke-Ratchet

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'GenericTests\.Unit\.LegTests\.GivenLeg_WhenMove_ThenMoves'
    }

    It 'GivenTestMovedFromTestToAGatedTestProjectThenQuarantined_WhenChecked_ThenFailsBecauseItExistedOnMaster' {
        # Given: the move keeps the namespace, so the test keeps its name
        Remove-Item (Join-Path $script:Repo 'Test/Unit/LegTests.cs')
        $quarantined = $script:MasterTests `
            -replace '(\[Fact\]\s+public void GivenLeg_WhenMove)', "[Fact]`n    [Quarantine(`"Flaky (MAY-2).`")]`n    public void GivenLeg_WhenMove"
        Set-TestFile $quarantined 'Mayday/MaydayTests/Unit/LegTests.cs'
        Save-Commit

        # When
        $result = Invoke-Ratchet

        # Then
        $result.ExitCode | Should -Be 1
        $result.Output | Should -Match 'Test\.Unit\.LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master'
    }

    It 'GivenUncommittedQuarantine_WhenChecked_ThenHoldsBecauseOnlyCommitsArePushed' {
        # Given
        Set-TestFile ($script:MasterTests -replace '(\[Fact\]\r?\n    public void GivenLeg_WhenMove)', "[Quarantine(`"x`")]`n    `$1")

        # When
        $result = Invoke-Ratchet

        # Then
        $result.ExitCode | Should -Be 0
    }
}

Describe 'quarantine-rules.ps1' {
    BeforeEach {
        # Given: master holds the small test file; the branch starts from it
        $script:Master = [ordered]@{ 'Test/Unit/LegTests.cs' = $script:MasterTests }
        $script:Branch = Copy-Files $script:Master
    }

    It 'GivenExistingTestGainsTheQuarantineTraitDirectly_WhenChecked_ThenFailsNamingIt' {
        # Given: the gate decides quarantine by the trait, so setting it by hand quarantines the test too
        Set-BranchFile ($script:MasterTests -replace '(\[Fact\]?
    public void GivenLeg_WhenMove)', "[Trait(`"Quarantine`", `"true`")]`n    `$1")

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master and is now quarantined'
    }

    It 'GivenExistingTestGainsQuarantineOnTheDeclarationLine_WhenChecked_ThenFailsNamingIt' {
        # Given: the attributes and the method share one line
        Set-BranchFile ($script:MasterTests -replace '\[Fact\]\r?\n    public void GivenLeg_WhenMove', '[Fact, Quarantine("Broken (MAY-2).")] public void GivenLeg_WhenMove')

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master and is now quarantined'
    }

    It 'GivenExistingTestGainsQuarantineByFullAttributeName_WhenChecked_ThenFailsNamingIt' -TestCases @(
        @{ Attribute = '[QuarantineAttribute("Broken (MAY-2).")]' }
        @{ Attribute = '[TraitAttribute("Quarantine", "true")]' }
    ) {
        # Given: C# accepts an attribute's class name with its Attribute suffix
        Set-BranchFile ($script:MasterTests -replace '(\[Fact\]\r?\n    public void GivenLeg_WhenMove)', "$Attribute`n    `$1")

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master and is now quarantined'
    }

    It 'GivenQuarantineSeparatedFromItsTestByANonCodeLine_WhenChecked_ThenFailsNamingIt' -TestCases @(
        @{ Between = '#pragma warning disable xUnit1004' }
        @{ Between = '/* known failure */' }
    ) {
        # Given: preprocessor lines and block comments may sit between an attribute and its declaration
        Set-BranchFile ($script:MasterTests -replace '(\[Fact\]\r?\n)(    public void GivenLeg_WhenMove)', "`$1    [Quarantine(`"Broken (MAY-2).`")]`n    $Between`n`$2")

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master and is now quarantined'
    }

    It 'GivenExistingTestGainsSkip_WhenChecked_ThenFailsNamingIt' {
        # Given
        Set-BranchFile ($script:MasterTests -replace '\[Fact\](\r?\n    public void GivenLeg_WhenMove)', '[Fact(Skip = "later")]$1')

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'LegTests\.GivenLeg_WhenMove_ThenMoves .*is now skipped'
    }

    It 'GivenExistingClassGainsQuarantine_WhenChecked_ThenFailsNamingTheClass' {
        # Given
        Set-BranchFile ($script:MasterTests -replace '\[TestSubject', "[Quarantine(`"All broken.`")]`n[TestSubject")

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'LegTests \(.*existed on master and is now quarantined'
    }

    It 'GivenNewTestQuarantinedWithIssue_WhenChecked_ThenHolds' {
        # Given: the reason spans lines, as long reasons do
        Set-BranchFile ($script:MasterTests -replace '(?s)\}\s*$', @'

    [Fact]
    [Quarantine("Assertion mismatch on the new expectation, "
        + "fixed by MAY-3.")]
    void GivenLeg_WhenLift_ThenLifts()
    {
    }
}
'@)

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -BeNullOrEmpty
    }

    It 'GivenNewTestQuarantinedWithoutIssue_WhenChecked_ThenFails' {
        # Given
        Set-BranchFile ($script:MasterTests -replace '(?s)\}\s*$', @'

    [Fact]
    [Quarantine("Fails, will look at it [someday].")]
    void GivenLeg_WhenLift_ThenLifts()
    {
    }
}
'@)

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'LegTests\.GivenLeg_WhenLift_ThenLifts .*new test quarantined without a MAY- issue'
    }

    It 'GivenQuarantineRemoved_WhenChecked_ThenHolds' {
        # Given
        Set-BranchFile ($script:MasterTests -replace '    \[Quarantine\("Assertion mismatch, known \(MAY-1\)\."\)\]\r?\n', '')

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -BeNullOrEmpty
    }

    It 'GivenQuarantinedTestMovedToAnotherFile_WhenChecked_ThenHolds' {
        # Given
        $script:Branch.Remove('Test/Unit/LegTests.cs')
        Set-BranchFile $script:MasterTests 'Test/Integration/LegTests.cs'

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -BeNullOrEmpty
    }

    It 'GivenSkipAssignedInAConstructorBody_WhenChecked_ThenIsNotATestMark' {
        # Given: physical test attributes set Skip in their constructors; that is not a skipped test
        Set-BranchFile -Path 'Test/Utilities/RobotFactAttribute.cs' -Content @'
public sealed class RobotFactAttribute : FactAttribute
{
    public RobotFactAttribute()
    {
        if (!TestConfiguration.IsRobotClearToMove())
            Skip = TestConfiguration.MaydayRobotIsNotClearToMoveReason;
    }
}
'@

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -BeNullOrEmpty
    }

    Context 'a class quarantined as a whole on master' {
        BeforeEach {
            # Given: master quarantines a whole class, with a reason that names no issue, next to an unquarantined class
            Set-BranchFile -Path 'Test/Unit/ArmTests.cs' -Content @'
namespace Test.Unit;

[Quarantine("All broken, cause unknown.")]
public class ArmTests
{
    [Fact]
    public void GivenArm_WhenLift_ThenLifts()
    {
    }
}

public class HandTests
{
    [Fact]
    public void GivenHand_WhenGrip_ThenGrips()
    {
    }
}
'@
            $script:Master = Copy-Files $script:Branch
        }

        It 'GivenNewTestAddedToTheQuarantinedClass_WhenChecked_ThenFailsBecauseItsReasonNamesNoIssue' {
            # Given
            Set-BranchFile -Path 'Test/Unit/ArmTests.cs' -Content ($script:Branch['Test/Unit/ArmTests.cs'] -replace
                '(    public void GivenArm_WhenLift_ThenLifts\(\)\r?\n    \{\r?\n    \}\r?\n)', "`$1`n    [Fact]`n    public void GivenArm_WhenDrop_ThenDrops()`n    {`n    }`n")

            # When
            $violations = Get-Violations

            # Then
            $violations | Should -Not -BeNullOrEmpty
            $violations -join "`n" | Should -Match 'ArmTests\.GivenArm_WhenDrop_ThenDrops .*new test quarantined without a MAY- issue'
        }

        It 'GivenExistingTestMovedIntoTheQuarantinedClass_WhenChecked_ThenFailsNamingIt' {
            # Given: HandTests' test moves into ArmTests
            Set-BranchFile -Path 'Test/Unit/ArmTests.cs' -Content @'
namespace Test.Unit;

[Quarantine("All broken, cause unknown.")]
public class ArmTests
{
    [Fact]
    public void GivenArm_WhenLift_ThenLifts()
    {
    }

    [Fact]
    public void GivenHand_WhenGrip_ThenGrips()
    {
    }
}
'@

            # When
            $violations = Get-Violations

            # Then: by name it is new to ArmTests, so it needs an issue, which the class reason lacks
            $violations | Should -Not -BeNullOrEmpty
            $violations -join "`n" | Should -Match 'ArmTests\.GivenHand_WhenGrip_ThenGrips'
        }

        It 'GivenTestMovedIntoTheQuarantinedClassAfterANestedType_WhenChecked_ThenFailsNamingIt' -TestCases @(
            @{ Nested = '    public record TestInput(string Id);' }
            @{ Nested = "    public sealed class Helper`n    {`n        public int Value { get; } = 1;`n    }" }
        ) {
            # Given: test classes nest TestInput records and helpers; HandTests' test moves in after one
            Set-BranchFile -Path 'Test/Unit/ArmTests.cs' -Content @"
namespace Test.Unit;

[Quarantine("All broken, cause unknown.")]
public class ArmTests
{
$Nested

    [Fact]
    public void GivenArm_WhenLift_ThenLifts()
    {
    }

    [Fact]
    public void GivenHand_WhenGrip_ThenGrips()
    {
    }
}
"@

            # When
            $violations = Get-Violations

            # Then
            $violations | Should -Not -BeNullOrEmpty
            $violations -join "`n" | Should -Match 'Test\.Unit\.ArmTests\.GivenHand_WhenGrip_ThenGrips '
        }

        It 'GivenHelperMethodAddedToTheQuarantinedClass_WhenChecked_ThenHoldsBecauseItIsNoTest' {
            # Given: fixing a quarantined class often adds helpers, which carry no test attribute
            Set-BranchFile -Path 'Test/Unit/ArmTests.cs' -Content ($script:Branch['Test/Unit/ArmTests.cs'] -replace
                '(    public void GivenArm_WhenLift_ThenLifts\(\)\r?\n    \{\r?\n    \}\r?\n)', "`$1`n    static int Twice(int value)`n    {`n        return value * 2;`n    }`n")

            # When
            $violations = Get-Violations

            # Then
            $violations | Should -BeNullOrEmpty
        }

        It 'GivenQuarantinedClassUnchanged_WhenChecked_ThenHolds' {
            # Given
            Set-BranchFile ($script:MasterTests -replace 'var leg = new Leg\(\);', 'var leg = new Leg(2);')

            # When
            $violations = Get-Violations

            # Then
            $violations | Should -BeNullOrEmpty
        }
    }

    It 'GivenMultiLineRecordAddedAboveAnExistingTestThatGainsQuarantine_WhenChecked_ThenFailsNamingIt' {
        # Given: a positional record whose parameters span lines has no body, so it opens no scope
        Set-BranchFile ($script:MasterTests -replace '(\[Fact\]\r?\n    public void GivenLeg_WhenMove)',
            "public record TestInput(`n        string Id,`n        int Value);`n`n    [Quarantine(`"Broken (MAY-2).`")]`n    `$1")

        # When
        $violations = Get-Violations

        # Then
        $violations | Should -Not -BeNullOrEmpty
        $violations -join "`n" | Should -Match 'Test\.Unit\.LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master and is now quarantined'
    }

    Context 'two test classes with the same name in different namespaces' {
        BeforeEach {
            # Given: master has an Integration and a Unit LegTests; only the Integration twin's test is quarantined
            $script:Twin = @'
namespace Test.__NS__;

public class LegTests
{
    [Fact]
    __MARK__
    public void GivenLeg_WhenMove_ThenMoves()
    {
    }

    [Fact]
    public void GivenLeg_WhenStep_ThenSteps()
    {
    }
}
'@
            Set-BranchFile ($script:Twin -replace '__NS__', 'Integration' -replace '__MARK__', '[Quarantine("Broken (MAY-1).")]') 'Test/Integration/LegTests.cs'
            Set-BranchFile ($script:Twin -replace '__NS__', 'Unit.Twin' -replace '__MARK__', '') 'Test/Unit/Twin/LegTests.cs'
            $script:Master = Copy-Files $script:Branch
        }

        It 'GivenTheOtherTwinsExistingTestGainsQuarantine_WhenChecked_ThenFailsNamingItsNamespace' {
            # Given
            Set-BranchFile ($script:Twin -replace '__NS__', 'Unit.Twin' -replace '__MARK__', '[Quarantine("Broken too (MAY-2).")]') 'Test/Unit/Twin/LegTests.cs'

            # When
            $violations = Get-Violations

            # Then
            $violations | Should -Not -BeNullOrEmpty
            $violations -join "`n" | Should -Match 'Test\.Unit\.Twin\.LegTests\.GivenLeg_WhenMove_ThenMoves .*existed on master and is now quarantined'
        }

        It 'GivenNewTestNamedLikeAnExistingTestInAnotherNamespace_WhenQuarantinedWithIssue_ThenHolds' {
            # Given: both twins declare GivenLeg_WhenStep_ThenSteps, unquarantined; a class in a new namespace is new
            $new = $script:Twin -replace '__NS__', 'Unit.Other' -replace '__MARK__', '' -replace '(\[Fact\]\r?\n    public void GivenLeg_WhenStep)', "[Quarantine(`"New and broken (MAY-3).`")]`n    `$1"
            Set-BranchFile $new 'Test/Unit/Other/LegTests.cs'

            # When
            $violations = Get-Violations

            # Then
            $violations | Should -BeNullOrEmpty
        }
    }
}
