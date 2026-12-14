#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
# Tests for quality-gates/coverage-ratchet.ps1.
#
# The functions are pure: data in, data out. Most cases hand them git diff text and coverage records written here; one
# case reads the diff from a scratch git repository, so the parser is held to git's real output too. Names follow the
# repo's Given/When/Then convention.

BeforeAll {
    . (Join-Path $PSScriptRoot '..\coverage-ratchet.ps1')

    # A coverage record as the comparison reads it: a line of a file, and the runs that covered it (none: uncovered).
    function L([string] $Path, [int] $Line, [string[]] $CoveredBy = @()) {
        [pscustomobject]@{ Path = $Path; Line = $Line; CoveredBy = $CoveredBy }
    }

    # Lines 1..$Count of a file, each covered by $Run (or uncovered when $Run is empty).
    function Lines([string] $Path, [int[]] $Numbers, [string] $Run = 'HF') {
        foreach ($n in $Numbers) { L $Path $n @(@($Run) | Where-Object { $_ }) }
    }

    $script:Projects = @(
        [pscustomobject]@{ Name = 'Generic'; Folder = 'Generic'; Assembly = 'Generic' }
        [pscustomobject]@{ Name = 'Mayday'; Folder = 'Mayday/Mayday'; Assembly = 'Mayday' }
        [pscustomobject]@{ Name = 'Ellie'; Folder = 'Ellie/EllieMain'; Assembly = 'EllieMain' }
    )

    # Compare-Coverage with the defaults of a branch that changes nothing.
    function Compare-Case([object[]] $Base = @(), [object[]] $HardwareFree = @(), [object[]] $Merged = $null,
        [string] $Diff = '', [string[]] $Untracked = @(), [string[]] $Exemptions = @(), [string[]] $BaseExemptions = $null,
        [string[]] $Reported = @('Generic', 'Mayday', 'EllieMain'), [string[]] $SourceFiles = @(), [switch] $SkipBaseline) {
        if ($null -eq $Merged) { $Merged = $HardwareFree }
        if ($null -eq $BaseExemptions) { $BaseExemptions = $Exemptions }
        Compare-Coverage -Base $Base -BranchHardwareFree $HardwareFree -BranchMerged $Merged `
            -ChangedLines (Get-ChangedLineMap -DiffText $Diff -UntrackedFiles $Untracked) -Exemptions $Exemptions `
            -BaseExemptions $BaseExemptions -ProductionProjects $script:Projects -ReportedAssemblies $Reported `
            -SourceFiles $SourceFiles -SkipBaseline:$SkipBaseline
    }

    function Kinds($Result) { @($Result.Violations | ForEach-Object { "$($_.Kind) $($_.Path):$($_.Line)" }) }

    # A one-line edit of line 3 of Generic/Text.cs, which has 6 lines at the merge-base and on the branch.
    $script:EditLine3 = @'
diff --git a/Generic/Text.cs b/Generic/Text.cs
index 1111111..2222222 100644
--- a/Generic/Text.cs
+++ b/Generic/Text.cs
@@ -3 +3 @@ class Text
-        return a;
+        return b;
'@
}

Describe 'Get-ChangedLineMap' {
    It 'GivenANewFile_WhenMapped_ThenEveryLineIsNewAndItHasNoBasePath' {
        # Given
        $diff = @'
diff --git a/Generic/New.cs b/Generic/New.cs
new file mode 100644
index 0000000..3333333
--- /dev/null
+++ b/Generic/New.cs
@@ -0,0 +1,3 @@
+class New
+{
+}
'@

        # When
        $map = Get-ChangedLineMap -DiffText $diff

        # Then
        $entry = $map.Files['Generic/New.cs']
        $entry.BasePath | Should -BeNullOrEmpty
        1..3 | ForEach-Object { Test-NewLine $entry $_ | Should -BeTrue }
    }

    It 'GivenADeletedFile_WhenMapped_ThenItHasNoBranchLinesAndIsListedAsDeleted' {
        # Given
        $diff = @'
diff --git a/Generic/Old.cs b/Generic/Old.cs
deleted file mode 100644
index 3333333..0000000
--- a/Generic/Old.cs
+++ /dev/null
@@ -1,2 +0,0 @@
-class Old
-{}
'@

        # When
        $map = Get-ChangedLineMap -DiffText $diff

        # Then
        $map.Files.Keys | Should -BeNullOrEmpty
        $map.Deleted | Should -Be @('Generic/Old.cs')
    }

    It 'GivenAnEditedLine_WhenMapped_ThenOnlyThatLineIsNewAndTheOthersKeepTheirBaseLine' {
        # When
        $entry = (Get-ChangedLineMap -DiffText $script:EditLine3).Files['Generic/Text.cs']

        # Then
        @(1..6 | Where-Object { Test-NewLine $entry $_ }) | Should -Be @(3)
        ConvertTo-BranchLine $entry 3 | Should -BeNullOrEmpty
        ConvertTo-BranchLine $entry 4 | Should -Be 4
    }

    It 'GivenInsertedAndDeletedLines_WhenMapped_ThenUnchangedLinesAreShiftedToTheirBranchLines' {
        # Given: two lines inserted after base line 2, base lines 6 and 7 deleted
        $diff = @'
diff --git a/Generic/Text.cs b/Generic/Text.cs
index 1111111..2222222 100644
--- a/Generic/Text.cs
+++ b/Generic/Text.cs
@@ -2,0 +3,2 @@ class Text
+        var c = 1;
+        var d = 2;
@@ -6,2 +7,0 @@ class Text
-        x();
-        y();
'@

        # When
        $entry = (Get-ChangedLineMap -DiffText $diff).Files['Generic/Text.cs']

        # Then
        @(1..10 | Where-Object { Test-NewLine $entry $_ }) | Should -Be @(3, 4)
        @(1..9 | ForEach-Object { "$_=$(ConvertTo-BranchLine $entry $_)" }) |
            Should -Be @('1=1', '2=2', '3=5', '4=6', '5=7', '6=', '7=', '8=8', '9=9')
    }

    It 'GivenAHunkWithoutCounts_WhenMapped_ThenEachSideCountsOneLine' {
        # When: "@@ -3 +3 @@" means one line on each side
        $entry = (Get-ChangedLineMap -DiffText $script:EditLine3).Files['Generic/Text.cs']

        # Then
        Test-NewLine $entry 4 | Should -BeFalse
        ConvertTo-BranchLine $entry 2 | Should -Be 2
    }

    It 'GivenAddedLinesThatLookLikeDiffHeaders_WhenMapped_ThenTheyAreReadAsContent' {
        # Given: an added line "++ b" and a removed line "-- a" are content, not file headers
        $diff = @'
diff --git a/Generic/Text.cs b/Generic/Text.cs
index 1111111..2222222 100644
--- a/Generic/Text.cs
+++ b/Generic/Text.cs
@@ -3 +3,2 @@ class Text
--- a
+++ b
+@@ -1 +1 @@
'@

        # When
        $map = Get-ChangedLineMap -DiffText $diff

        # Then
        $map.Files.Keys | Should -Be @('Generic/Text.cs')
        @(1..6 | Where-Object { Test-NewLine $map.Files['Generic/Text.cs'] $_ }) | Should -Be @(3, 4)
    }

    It 'GivenARenamedFileWithOneEditedLine_WhenMappedFromRealGitOutput_ThenItKeepsItsBasePathAndOnlyThatLineIsNew' {
        # Given: a scratch repository where Generic/Text.cs moves to Generic/Words.cs and line 5 changes
        $repo = Join-Path $TestDrive "repo-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Force -Path (Join-Path $repo 'Generic') | Out-Null
        git -C $repo init -q
        git -C $repo config core.autocrlf false
        $lines = 1..12 | ForEach-Object { "    int Line$_ = $_;" }
        Set-Content -Path (Join-Path $repo 'Generic/Text.cs') -Value $lines
        git -C $repo add .
        git -C $repo -c user.name=t -c user.email=t@t commit -q -m base
        git -C $repo mv Generic/Text.cs Generic/Words.cs
        $lines[4] = '    int Line5 = 55;'
        Set-Content -Path (Join-Path $repo 'Generic/Words.cs') -Value $lines

        # When
        $diff = (git -C $repo -c core.quotepath=false diff -M -U0 --no-color --no-ext-diff HEAD) -join "`n"
        $map = Get-ChangedLineMap -DiffText $diff

        # Then
        $entry = $map.Files['Generic/Words.cs']
        $entry.BasePath | Should -Be 'Generic/Text.cs'
        $map.ByBasePath['Generic/Text.cs'].Path | Should -Be 'Generic/Words.cs'
        @(1..12 | Where-Object { Test-NewLine $entry $_ }) | Should -Be @(5)
        ConvertTo-BranchLine $entry 6 | Should -Be 6
    }

    It 'GivenAnUntrackedFile_WhenMapped_ThenEveryLineIsNew' {
        # When
        $entry = (Get-ChangedLineMap -DiffText '' -UntrackedFiles @('Generic/Draft.cs')).Files['Generic/Draft.cs']

        # Then
        $entry.BasePath | Should -BeNullOrEmpty
        Test-NewLine $entry 1 | Should -BeTrue
        Test-NewLine $entry 400 | Should -BeTrue
    }
}

Describe 'Compare-Coverage' {
    It 'GivenAnUnchangedBranchWithTheSameCoverage_WhenCompared_ThenNoViolation' {
        # Given
        $lines = @(Lines 'Generic/Text.cs' 1, 2) + @(L 'Generic/Text.cs' 3)

        # When
        $result = Compare-Case -Base $lines -HardwareFree $lines

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenANewFileWithAnUncoveredLine_WhenCompared_ThenThatLineIsAnUncoveredChangedLine' {
        # Given
        $branch = @(L 'Generic/New.cs' 3 'HF') + @(L 'Generic/New.cs' 4)

        # When
        $result = Compare-Case -HardwareFree $branch -Untracked 'Generic/New.cs'

        # Then
        Kinds $result | Should -Be @('UncoveredChangedLine Generic/New.cs:4')
    }

    It 'GivenAnEditedLineThatIsUncovered_WhenCompared_ThenItIsAnUncoveredChangedLine' {
        # Given
        $base = @(Lines 'Generic/Text.cs' 2, 3, 4)
        $branch = @(Lines 'Generic/Text.cs' 2, 4) + @(L 'Generic/Text.cs' 3)

        # When
        $result = Compare-Case -Base $base -HardwareFree $branch -Diff $script:EditLine3

        # Then: the base line 3 changed, so it is not dropped, only uncovered
        Kinds $result | Should -Be @('UncoveredChangedLine Generic/Text.cs:3')
    }

    It 'GivenAnEditedLineOnlyAPhysicalRunCovers_WhenCompared_ThenItIsCovered' {
        # Given: physical coverage counts for diff coverage
        $hardwareFree = @(Lines 'Generic/Text.cs' 2, 4) + @(L 'Generic/Text.cs' 3)
        $merged = @(Lines 'Generic/Text.cs' 2, 4) + @(L 'Generic/Text.cs' 3 'Physical test T.Bus.Moves')

        # When
        $result = Compare-Case -Base (Lines 'Generic/Text.cs' 2, 4) -HardwareFree $hardwareFree -Merged $merged -Diff $script:EditLine3

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenAnEditedLineThatIsNotCoverable_WhenCompared_ThenNoViolation' {
        # Given: line 3 is now a brace or a comment, which no tool can cover
        $branch = @(Lines 'Generic/Text.cs' 2, 4)

        # When
        $result = Compare-Case -Base (Lines 'Generic/Text.cs' 2, 3, 4) -HardwareFree $branch -Diff $script:EditLine3

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenMovedCode_WhenCompared_ThenTheMovedLinesCountAsChanged' {
        # Given: uncovered lines 3-4 move from Generic/Text.cs to the end of Generic/Other.cs, which had 2 lines
        $diff = @'
diff --git a/Generic/Other.cs b/Generic/Other.cs
index 1111111..2222222 100644
--- a/Generic/Other.cs
+++ b/Generic/Other.cs
@@ -2,0 +3,2 @@ class Other
+    void Moved() {
+        Old(); }
diff --git a/Generic/Text.cs b/Generic/Text.cs
index 3333333..4444444 100644
--- a/Generic/Text.cs
+++ b/Generic/Text.cs
@@ -3,2 +2,0 @@ class Text
-    void Moved() {
-        Old(); }
'@
        $base = @(L 'Generic/Text.cs' 3) + @(L 'Generic/Text.cs' 4)
        $branch = @(L 'Generic/Other.cs' 3) + @(L 'Generic/Other.cs' 4)

        # When
        $result = Compare-Case -Base $base -HardwareFree $branch -Diff $diff

        # Then: strict, as decided; a test: commit before the move is the way through
        Kinds $result | Should -Be @('UncoveredChangedLine Generic/Other.cs:3', 'UncoveredChangedLine Generic/Other.cs:4')
    }

    It 'GivenAnUnchangedLineCoveredAtTheMergeBaseAndNowUncovered_WhenCompared_ThenItIsDroppedNamingTheRunThatCoveredIt' {
        # Given: the only test of line 5 was deleted
        $base = @(L 'Generic/Text.cs' 5 'Hardware-free tests in GenericTests')
        $branch = @(L 'Generic/Text.cs' 5)

        # When
        $result = Compare-Case -Base $base -HardwareFree $branch

        # Then
        Kinds $result | Should -Be @('DroppedLine Generic/Text.cs:5')
        $result.Violations[0].Detail | Should -Match 'Hardware-free tests in GenericTests'
    }

    It 'GivenAnUnchangedLineOnlyAPhysicalRunCoversNow_WhenCompared_ThenItIsStillDropped' {
        # Given: no drop compares hardware-free coverage only
        $base = @(L 'Generic/Text.cs' 5 'HF')
        $hardwareFree = @(L 'Generic/Text.cs' 5)
        $merged = @(L 'Generic/Text.cs' 5 'Physical test T.Bus.Moves')

        # When
        $result = Compare-Case -Base $base -HardwareFree $hardwareFree -Merged $merged

        # Then
        Kinds $result | Should -Be @('DroppedLine Generic/Text.cs:5')
    }

    It 'GivenAnUnchangedLineThatShiftedAndStaysCovered_WhenCompared_ThenNoViolation' {
        # Given: line 4 at the merge-base is line 5 on the branch, after an inserted covered line 2
        $diff = @'
diff --git a/Generic/Text.cs b/Generic/Text.cs
index 1111111..2222222 100644
--- a/Generic/Text.cs
+++ b/Generic/Text.cs
@@ -1,0 +2 @@ class Text
+        var c = 1;
'@

        # When
        $result = Compare-Case -Base (Lines 'Generic/Text.cs' 4) -HardwareFree (Lines 'Generic/Text.cs' 2, 5) -Diff $diff

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenAnUnchangedLineThatIsNoLongerCoverable_WhenCompared_ThenItIsAViolation' {
        # Given: line 7 was coverable, uncovered, at the merge-base and the branch's reports no longer have it
        $base = @(Lines 'Generic/Text.cs' 6) + @(L 'Generic/Text.cs' 7)

        # When
        $result = Compare-Case -Base $base -HardwareFree (Lines 'Generic/Text.cs' 6)

        # Then
        Kinds $result | Should -Be @('NoLongerCoverable Generic/Text.cs:7')
    }

    It 'GivenAnOwnExcludeFromCodeCoverageAttributeOnAnUnchangedMethod_WhenCompared_ThenItsLinesAreNoLongerCoverable' {
        # Given: the branch declares its own ExcludeFromCodeCoverageAttribute in another namespace, which the compiler
        # ban cannot name but coverlet honours by its short name (ADR 0018), and puts it on the line above an unchanged
        # covered method. The method's lines 5-7 (now 6-8) vanish from the branch's reports.
        $diff = @'
diff --git a/Generic/Text.cs b/Generic/Text.cs
index 1111111..2222222 100644
--- a/Generic/Text.cs
+++ b/Generic/Text.cs
@@ -4,0 +5 @@ class Text
+    [Hidden.ExcludeFromCodeCoverage]
diff --git a/Generic/Hidden.cs b/Generic/Hidden.cs
new file mode 100644
index 0000000..3333333
--- /dev/null
+++ b/Generic/Hidden.cs
@@ -0,0 +1 @@
+namespace Hidden { public sealed class ExcludeFromCodeCoverageAttribute : System.Attribute { } }
'@
        $base = @(Lines 'Generic/Text.cs' 2, 5, 6, 7)

        # When
        $result = Compare-Case -Base $base -HardwareFree (Lines 'Generic/Text.cs' 2) -Diff $diff

        # Then
        Kinds $result | Should -Be @('NoLongerCoverable Generic/Text.cs:6', 'NoLongerCoverable Generic/Text.cs:7',
            'NoLongerCoverable Generic/Text.cs:8')
    }

    It 'GivenADeletedFile_WhenCompared_ThenItsBaseLinesAreNeitherDroppedNorNoLongerCoverable' {
        # Given
        $diff = @'
diff --git a/Generic/Old.cs b/Generic/Old.cs
deleted file mode 100644
index 3333333..0000000
--- a/Generic/Old.cs
+++ /dev/null
@@ -1,2 +0,0 @@
-class Old
-{}
'@

        # When
        $result = Compare-Case -Base (Lines 'Generic/Old.cs' 1, 2) -Diff $diff

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenARenamedFileWithOneEditedLine_WhenCompared_ThenItsUnchangedLinesAreComparedUnderTheNewName' {
        # Given: Generic/Text.cs moved to Generic/Words.cs, line 3 edited and covered, line 5 lost its test
        $diff = @'
diff --git a/Generic/Text.cs b/Generic/Words.cs
similarity index 90%
rename from Generic/Text.cs
rename to Generic/Words.cs
index 1111111..2222222 100644
--- a/Generic/Text.cs
+++ b/Generic/Words.cs
@@ -3 +3 @@ class Text
-        return a;
+        return b;
'@
        $base = @(Lines 'Generic/Text.cs' 3, 4, 5)
        $branch = @(Lines 'Generic/Words.cs' 3, 4) + @(L 'Generic/Words.cs' 5)

        # When
        $result = Compare-Case -Base $base -HardwareFree $branch -Diff $diff

        # Then
        Kinds $result | Should -Be @('DroppedLine Generic/Words.cs:5')
    }

    It 'GivenAnExemptFile_WhenItsLinesAreUncoveredDroppedOrHidden_ThenNoViolation' {
        # Given
        $base = @(Lines 'Mayday/Mayday/Program.cs' 3, 4, 9)
        $branch = @(L 'Mayday/Mayday/Program.cs' 3) + @(L 'Mayday/Mayday/Program.cs' 20)
        $diff = @'
diff --git a/Mayday/Mayday/Program.cs b/Mayday/Mayday/Program.cs
index 1111111..2222222 100644
--- a/Mayday/Mayday/Program.cs
+++ b/Mayday/Mayday/Program.cs
@@ -19,0 +20 @@ class Program
+        Start();
'@

        # When
        $result = Compare-Case -Base $base -HardwareFree $branch -Diff $diff -Exemptions 'Mayday/Mayday/Program.cs' `
            -SourceFiles 'Mayday/Mayday/Program.cs'

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenAChangedInterfaceOnlyFile_WhenItsAssemblyIsReported_ThenNoViolation' {
        # Given: a file with no coverable line is absent from the reports while Generic is present
        $diff = @'
diff --git a/Generic/IText.cs b/Generic/IText.cs
index 1111111..2222222 100644
--- a/Generic/IText.cs
+++ b/Generic/IText.cs
@@ -3 +3 @@ interface IText
-    string A();
+    string B();
'@

        # When
        $result = Compare-Case -HardwareFree (Lines 'Generic/Text.cs' 1) -Diff $diff

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenAChangedFileInAProjectNoRunReports_WhenCompared_ThenItIsAnUnmeasuredProject' {
        # Given: no test run reports EllieMain, and a test file outside any production project also changes
        $diff = @'
diff --git a/Ellie/EllieMain/Wheel.cs b/Ellie/EllieMain/Wheel.cs
index 1111111..2222222 100644
--- a/Ellie/EllieMain/Wheel.cs
+++ b/Ellie/EllieMain/Wheel.cs
@@ -3 +3 @@ class Wheel
-        a();
+        b();
diff --git a/Ellie/EllieMainTests/WheelTests.cs b/Ellie/EllieMainTests/WheelTests.cs
index 1111111..2222222 100644
--- a/Ellie/EllieMainTests/WheelTests.cs
+++ b/Ellie/EllieMainTests/WheelTests.cs
@@ -3 +3 @@ class WheelTests
-        a();
+        b();
'@

        # When
        $result = Compare-Case -Diff $diff -Reported 'Generic', 'Mayday'

        # Then
        Kinds $result | Should -Be @('UnmeasuredProject Ellie/EllieMain:')
        $result.Violations[0].Detail | Should -Match 'EllieMain.*Ellie/EllieMain/Wheel\.cs'
    }

    It 'GivenAnUnchangedProjectNoRunReports_WhenCompared_ThenItIsNotAnUnmeasuredProject' {
        # When
        $result = Compare-Case -Diff $script:EditLine3 -HardwareFree (Lines 'Generic/Text.cs' 3) -Reported 'Generic'

        # Then
        $result.Violations | Should -BeNullOrEmpty
    }

    It 'GivenAnExemptionNamingAMissingFile_WhenCompared_ThenItIsAViolation' {
        # When
        $result = Compare-Case -Exemptions 'Mayday/Mayday/Program.cs', 'Gone/Program.cs' -SourceFiles 'Mayday/Mayday/Program.cs'

        # Then
        Kinds $result | Should -Be @('MissingExemption Gone/Program.cs:')
    }

    It 'GivenAnExemptionAddedSinceTheMergeBase_WhenCompared_ThenItIsANoticeNotAViolation' {
        # When
        $result = Compare-Case -Exemptions 'Mayday/Mayday/Program.cs', 'Generic/Text.cs' -BaseExemptions 'Mayday/Mayday/Program.cs' `
            -SourceFiles 'Mayday/Mayday/Program.cs', 'Generic/Text.cs'

        # Then
        $result.Violations | Should -BeNullOrEmpty
        $result.Notices | Should -Be @('Exemption added since the merge-base: Generic/Text.cs')
    }

    It 'GivenTheBaselineIsSkipped_WhenCompared_ThenOnlyChangedLinesAndUnmeasuredProjectsAreChecked' {
        # Given: a dropped line, a line no longer coverable and an uncovered changed line
        $base = @(Lines 'Generic/Text.cs' 3, 5, 7)
        $branch = @(L 'Generic/Text.cs' 3) + @(L 'Generic/Text.cs' 5)

        # When
        $result = Compare-Case -Base $base -HardwareFree $branch -Diff $script:EditLine3 -SkipBaseline

        # Then
        Kinds $result | Should -Be @('UncoveredChangedLine Generic/Text.cs:3')
    }
}

Describe 'Format-CoverageSummary' {
    BeforeAll {
        function V([string] $Kind, [string] $Path, $Line, [string] $Detail = '') {
            [pscustomobject]@{ Kind = $Kind; Path = $Path; Line = $Line; Detail = $Detail }
        }
        $Summary = @{ MergeBase = 'abc1234'; Key = 'k123'; BaselineSource = 'cached'; ReportPath = 'C:/r/report.txt' }
    }

    It 'GivenViolationsInReportMode_WhenFormatted_ThenSaysReportOnlyAndCountsEachKindAndListsThem' {
        # Given
        $violations = @(
            V 'UncoveredChangedLine' 'Generic/New.cs' 4
            V 'DroppedLine' 'Generic/Text.cs' 5 'covered at the merge-base by: HF'
            V 'UnmeasuredProject' 'Ellie/EllieMain' $null 'EllieMain: no test run reports its assembly'
        )

        # When
        $lines = @(Format-CoverageSummary -Violations $violations -Notices @('Exemption added since the merge-base: X.cs') `
            -Mode Report @Summary)

        # Then
        $lines | Should -Be @(
            '== C# coverage ratchet (report only: violations do not fail this run)'
            '   Baseline: merge-base abc1234, key k123, cached'
            '   Uncovered changed lines: 1'
            '   Dropped lines: 1'
            '   Lines no longer coverable: 0'
            '   Unmeasured projects: 1'
            '   Generic/New.cs:4  uncovered changed line'
            '   Generic/Text.cs:5  dropped line: covered at the merge-base by: HF'
            '   Ellie/EllieMain  unmeasured project: EllieMain: no test run reports its assembly'
            '   Notice: Exemption added since the merge-base: X.cs'
            '   Full report: C:/r/report.txt'
        )
    }

    It 'GivenNoViolationInEnforceMode_WhenFormatted_ThenSaysEnforcingAndCountsZero' {
        # When
        $lines = @(Format-CoverageSummary -Violations @() -Notices @() -Mode Enforce @Summary)

        # Then
        $lines[0] | Should -Be '== C# coverage ratchet (enforcing: any violation fails the push)'
        $lines[2..5] | Should -Be @('   Uncovered changed lines: 0', '   Dropped lines: 0', '   Lines no longer coverable: 0', '   Unmeasured projects: 0')
        $lines[-1] | Should -Be '   Full report: C:/r/report.txt'
    }

    It 'GivenAViolationOfAnotherKind_WhenFormatted_ThenItIsCountedAndListed' {
        # When
        $lines = @(Format-CoverageSummary -Violations @(V 'CoverletChanged' '' $null 'T.csproj 6.0.4 -> 6.0.5') `
            -Notices @() -Mode Report @Summary)

        # Then
        $lines | Should -Contain '   Coverlet changed: 1'
        $lines | Should -Contain '   coverlet changed: T.csproj 6.0.4 -> 6.0.5'
    }

    It 'GivenAWarning_WhenFormatted_ThenItFollowsTheBaselineLineAndCountsAsNoViolation' {
        # When
        $lines = @(Format-CoverageSummary -Warnings 'baseline unavailable: T.Flaky fails twice at the merge-base abc1234' `
            -Mode Enforce @Summary)

        # Then
        $lines[2] | Should -Be '   WARNING: baseline unavailable: T.Flaky fails twice at the merge-base abc1234'
        $lines[3..6] | Should -Be @('   Uncovered changed lines: 0', '   Dropped lines: 0', '   Lines no longer coverable: 0', '   Unmeasured projects: 0')
    }

    It 'GivenMoreViolationsThanTheLimit_WhenFormatted_ThenListsTheFirst20AndSaysHowManyMoreTheReportHolds' {
        # Given
        $violations = @(1..25 | ForEach-Object { V 'UncoveredChangedLine' 'Generic/New.cs' $_ })

        # When
        $lines = @(Format-CoverageSummary -Violations $violations -Notices @() -Mode Enforce @Summary)

        # Then
        @($lines | Where-Object { $_ -match 'Generic/New\.cs:\d+  uncovered' }) | Should -HaveCount 20
        $lines | Should -Contain '   ... and 5 more in the full report'
        $lines | Should -Contain '   Generic/New.cs:20  uncovered changed line'
        $lines | Should -Not -Contain '   Generic/New.cs:21  uncovered changed line'
    }
}
