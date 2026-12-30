# quality-gates

## Responsibility

Portable code quality gates for Claude Code. The folder has no Mayday-specific paths; copy it into another .NET repository to reuse it. It holds three gates:

- **Cyclomatic complexity**, at most 12 per method, enforced by the .NET SDK analyzer CA1502 ([ADR 0008](../docs/adr/0008-cyclomatic-complexity-gate-with-ca1502.md)).
- **Cognitive complexity**, which also counts nesting, at most 10 per method or accessor, enforced by Sonar's analyzer S3776 ([ADR 0028](../docs/adr/0028-cognitive-complexity-limit-with-sonar-s3776.md)).
- **The coverage ratchet's comparison** ([ADR 0018](../docs/adr/0018-coverage-ratchet-against-the-merge-base.md)): after a branch, every uncovered line was already uncovered at the merge-base and is unchanged since. Only the comparison lives here; measuring the coverage is the repository's own work (in Mayday, `scripts/coverage.ps1`).

## Public APIs

- `complexity-gate.ps1 [-ProjectRoot <dir>] [-Target <sln|csproj>] [-InitBaseline] [-UpdateBaseline] [-BuildCommand <scriptblock>]`: builds the target (default: the only `.sln`, else the only `.csproj`) with `dotnet build`, or with `-BuildCommand`, which receives the build arguments and returns the build output, so tests can report chosen warnings without compiling. Exit 0 when it builds; exit 2 with the CA1502 and S3776 errors (place and complexity) or, for any other build failure, the tail of the build output. With a `complexity-baseline.json` it runs in baseline mode, see below.
- `complexity-hook.ps1 [-GateScript] [-ProjectRoot]`: Claude Code `PostToolUse` hook. Reads the hook JSON on stdin, skips anything but `.cs` files, otherwise runs the gate and exits 2 with its message so Claude fixes the method while it is still in context.
- `coverage-ratchet.ps1`, dot-sourced. Pure functions: they take git diff text and coverage records as plain data, read no files and run no tools.
  - `Get-ChangedLineMap -DiffText -UntrackedFiles`: reads `git diff -M -U0 --no-color <merge-base>` (with `core.quotepath=false`) and the untracked files into, per branch file, its path at the merge-base and its hunks; also the deleted files. `Test-NewLine` says whether a branch line is added or changed, `ConvertTo-BranchLine` where a merge-base line is on the branch (nothing when it was removed or changed). Moved lines are new where they arrive.
  - `Compare-Coverage -Base -BranchHardwareFree -BranchMerged -ChangedLines -Exemptions -BaseExemptions -ProductionProjects -ReportedAssemblies -SourceFiles [-SkipBaseline]`: coverage records are `{ Path; Line; CoveredBy }`. Returns `{ Violations; Notices }`, violations `{ Kind; Path; Line; Detail }` of the kinds `UncoveredChangedLine` (a new line coverable in the merged set and covered by no run), `DroppedLine` (an unchanged line the merge-base's hardware-free tests covered, now uncovered by the branch's), `NoLongerCoverable` (an unchanged line coverable at the merge-base that the branch's hardware-free set no longer reports, however it was hidden), `UnmeasuredProject` (a changed `.cs` file of a production project whose assembly no run reports) and `MissingExemption`. Exempt files are skipped for the first three; `-SkipBaseline` skips the two that need the merge-base. Notices name exemptions added since the merge-base.
  - `Format-CoverageSummary -Violations -Notices -Mode Report|Enforce -MergeBase -Key -BaselineSource -ReportPath [-Limit 20]`: the fixed summary lines, ending with the report path.
- `install/`: files to copy into the target repository root.
  - `CodeMetricsConfig.txt`: the cyclomatic threshold (`CA1502: 12`).
  - `SonarLint.xml`: the cognitive threshold (S3776: 10).
  - `SonarRules.globalconfig`: turns every rule of the Sonar package off, so only a rule named in `.editorconfig` runs.
  - `Directory.Build.props`: registers those files as analyzer inputs and adds the pinned `SonarAnalyzer.CSharp` package.
  - `.editorconfig`: turns CA1502 and S3776 into build errors.
  - `hooks.snippet.json`: `PostToolUse` and `Stop` hook entries for `.claude/settings.json`.

## Install in another repository

1. Copy `quality-gates/` and the files in `install/` (all but `hooks.snippet.json` to the repo root; merge if they exist).
2. Merge `hooks.snippet.json` into `.claude/settings.json`.
3. Optionally add `quality-gates/Tests` to the repo's Pester run (Pester 5+).

## Dependencies

PowerShell 5.1, the .NET SDK (CA1502 ships in its analyzers), the NuGet package `SonarAnalyzer.CSharp` 9.32.0.97167 (S3776; the last LGPL version, see [ADR 0028](../docs/adr/0028-cognitive-complexity-limit-with-sonar-s3776.md) before updating it) and Pester 5+ for the tests.

## Invariants

- Each threshold has one source: `CodeMetricsConfig.txt` and `SonarLint.xml`. The scripts never pass a threshold.
- The build itself fails above a threshold, so `dotnet build`, the IDE and [`scripts\gate.ps1`](../scripts/README.md) enforce it too; these scripts are the early warning, not the only check.
- No baseline here: this repository has no violations. For a repository that does, use baseline mode below and never raise the threshold.
- A method that must exceed a limit uses `[SuppressMessage("Maintainability", "CA1502", Justification = "...")]`, or the same with `"S3776"`, with a real reason. Generated code is not analyzed.
- The coverage comparison is pure, so `Tests/CoverageRatchet.Tests.ps1` checks it with data only (one case reads real `git diff` output from a scratch repository).
- Tests in `Tests` build a scratch project with the real `dotnet build` (gate), except the baseline tests that only compare, which use a fake build that one test checks against the real one. They replace the gate with a fake (hook) and check the wiring: root config files equal `install/`, the settings hook equals the snippet, hook scripts exist, every CA1502 and S3776 suppression has a justification. ([ADR 0007](../docs/adr/0007-infrastructure-code-is-tested-like-product-code.md))

## Related Records

[ADR 0028](../docs/adr/0028-cognitive-complexity-limit-with-sonar-s3776.md), [ADR 0008](../docs/adr/0008-cyclomatic-complexity-gate-with-ca1502.md), [ADR 0006](../docs/adr/0006-run-quality-gates-locally.md), [ADR 0018](../docs/adr/0018-coverage-ratchet-against-the-merge-base.md), [C# coverage ratchet against the merge-base](../knowledge/task-summaries/may-60-coverage-ratchet.md), [The coverage ratchet pairs lines by diff alignment](../knowledge/findings/coverage-ratchet-pairs-lines-by-diff-alignment.md), [In the script tests, setup cost more than the behavior under test](../knowledge/lessons-learned/setup-cost-more-than-the-behavior-under-test.md)

## Baseline mode (existing violations)

Baseline mode covers CA1502 only. A repository whose code breaks S3776 leaves that rule out of its `.editorconfig`, or starts with a higher limit in `SonarLint.xml`.

CA1502 has no baseline of its own, so `complexity-gate.ps1` adds a ratchet: "no worse than today".

1. In the target repository set `dotnet_diagnostic.CA1502.severity = warning` in `.editorconfig`, so plain builds pass while violations exist.
2. `complexity-gate.ps1 -InitBaseline` writes `complexity-baseline.json`: for each `relative/path.cs::MethodName` the complexities of its violations, highest first (one per overload). Commit it.
3. With that file present the gate tolerates the recorded violations. It exits 2 on a new violation (`NEW`) or on a recorded method that grew (`GREW`). It builds with `WarningsNotAsErrors=CA1502`, so `TreatWarningsAsErrors` projects still pass.
4. When a method improves or is fixed the gate says so. `-UpdateBaseline` records the lower value and drops fixed methods. It refuses, leaving the file untouched, when anything is new or worse, so the baseline can only go down.

Limits: line numbers are not recorded, so unrelated edits do not matter, but moving a method to another file or renaming it makes it look new. The checks are driven by the build's CA1502 warnings, so a project that does not compile has no baseline result. The suppression test and the root-equals-`install/` wiring tests apply as before.
