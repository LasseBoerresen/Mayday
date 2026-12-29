# A C# coverage ratchet against the merge-base

## Status

Accepted; enforcing in pre-push since [MAY-119: Need: pre-push fails on uncovered changed C# or a coverage drop](https://linear.app/mayday-robot/issue/MAY-119). Amends [ADR 0006](0006-run-quality-gates-locally.md) (what the gate runs) and [ADR 0011](0011-pre-push-gate-drives-the-robot.md) (what the pre-push gate runs). Supersedes the hand-raised thresholds file planned in the [gating task summary](../../knowledge/task-summaries/pr-gating-and-test-baseline.md). The full design, with every rejected option, is [docs/designs/may-60-coverage-ratchet.md](../designs/may-60-coverage-ratchet.md).

## Context

The gate runs the tests but cannot tell which code they run. A change can add a class with no test, and a deleted test or assertion can leave old code untested, without the gate noticing; the quarantine ratchet sees only quarantines and skips ([ADR 0011](0011-pre-push-gate-drives-the-robot.md) leaves deleted tests to review). `coverlet.collector` was referenced by every test project, but nothing collected or read coverage. The earlier plan, a committed thresholds file raised by hand, has no owner: the owner sees no value in raising it, and the pre-push hook cannot add a commit to the push it checks.

## Decision

- **The rule**, compared with the commit the branch started from on `origin/master` (`git merge-base HEAD origin/master`): every line the branch adds or changes in production C# is covered (diff coverage), and an unchanged line that hardware-free tests covered at the merge-base stays covered (no drop). Nothing is stored in the repository and nobody raises a threshold.
- **Pre-push only.** Coverage runs in `gate.ps1 -Physical` (Release), never in the Stop hook's gate. A second Stop hook measures the baseline of `origin/master` in the background, so the push finds it in the cache or waits for it ([MAY-170: Need: a push reads the merge-base's coverage from the cache instead of measuring it](https://linear.app/mayday-robot/issue/MAY-170)). It starts only while the robot's adapter is present, as it is in every push. No line may be covered only without the robot: a baseline measured then would fail every push.
- **Two sets from one push:** the hardware-free set (the hardware-free test runs) for no drop, and the merged set (plus every physical method run) for diff coverage. Quarantined runs collect nothing. Production code is every non-test project in `Mayday.sln`, `TestSupport` included.
- **Strict:** 100% of changed lines, and moved or extracted lines count as changed. A line no test can reach is a reason to delete it; moving old uncovered code needs a `test:` commit first.
- **One configuration:** `coverage.runsettings` (coverlet's JSON format, `SingleHit`, no test assembly), passed by the gate itself, holds no exclusion; a Pester test fails when it does.
- **`[ExcludeFromCodeCoverage]` is banned in the compiler:** the root `Directory.Build.targets` adds BannedApiAnalyzers with `BannedSymbols.txt` and makes RS0030 an error in every project.
- **Exemptions** (with MAY-119): a committed list, `coverage-exemptions.txt` at the repository root, of three files the gate cannot run (the two `Program.cs` files and the Dynamixel native interop), each with its reason and how to shrink it, which can only shrink. Adding an entry takes a Critical pull request, the only override.
- **A failing merge-base test** (with MAY-119) is retried once; if it fails again, or the merge-base does not build, the baseline is unavailable and nothing is cached. An unavailable baseline is a loud warning, never a failure, in both modes: no drop and coverability are skipped, while changed lines and unmeasured projects are still enforced (owner decision during MAY-119: a fix for a broken merge-base is pushed against that same merge-base, and `--no-verify` is not allowed).
- **No SDK pin:** `dotnet --version` is part of the baseline's cache key instead.
- **Report only before enforcing:** pre-push first prints and writes the coverage report without failing on it. Enforcing starts once `scripts/coverage-stability.ps1` shows 25 hardware-free runs in a row with no line flipping between covered and uncovered and the real-clock cadence test green in all of them.

The gate collects coverage from every run that is not quarantined, writes `<git dir>/gate-results/coverage/report.txt` with every coverable line and the runs that covered it, and ends its output with covered and coverable lines per production project for both sets, then the ratchet's violations. A report that cannot be produced, such as a run that left no coverlet report, fails the gate in any mode; a violation fails it in `Enforce` mode, which pre-push uses since MAY-119.

## Alternatives Considered

- A committed thresholds file raised by hand, or one the gate raises itself.
- A global or per-file coverage percentage.
- Diff coverage alone, with no baseline.
- Comparing with the tip of `origin/master` instead of the merge-base.
- Physical coverage in no drop, measured on the robot at the merge-base.
- Coverage at every Claude Code Stop in the first version.
- Blocking from the first pull request.
- Banning the attribute by searching the C# text, or by reading coverlet's output.

The [design](../designs/may-60-coverage-ratchet.md#alternatives-considered) gives each one's reason for rejection.

## Why

The merge-base raises the bar on every merge with no number to maintain, and compares a branch only with its own starting point, as the quarantine ratchet does. Line-level rules fail only on real gaps and name the lines, where a percentage falls when covered code is deleted and hides new gaps behind easy coverage. The compiler resolves `System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute` under any name or alias, which a text search cannot ([lesson](../../knowledge/lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md)). Report only comes first because instrumentation's effect on timing tests, and whether lines flip between runs, are unknown; each failed pre-push retry drives the robot again.

## Consequences

- Benefits: new untested code and lost coverage become visible on every code push, with the lines named; once enforcing, deleting the only test of an unchanged method fails the push.
- Costs: coverage adds a few seconds per test run; a baseline cache miss (MAY-119) adds one Release build and hardware-free test run of the merge-base, in the background when the Stop hook sees the commit before the push does. Every project carries the BannedApiAnalyzers package.
- Limitations: the background measurement, like every hardware-free run, opens the robot's adapter for a few milliseconds without the robot lock, which can rarely fail a push that opens it in the same moment. Coverage shows that a line ran, not that a test checked it; mutation testing is the later step. Lines only physical tests cover can lose coverage unnoticed; review covers that, as ADR 0011 accepts for deleted tests. coverlet 6.0.4 also honours any attribute class whose short name is `ExcludeFromCodeCoverageAttribute` or `ExcludeFromCoverageAttribute`, in any namespace, and a runsettings file cannot turn that off; the ban names only the `System.Diagnostics.CodeAnalysis` type, so a project that declares such an attribute of its own is not caught by the build and is left to review. Branch coverage, PowerShell coverage ([MAY-116](https://linear.app/mayday-robot/issue/MAY-116)) and the optional GitHub workflow are not measured.

## Related Components

`scripts/gate.ps1`, `scripts/coverage.ps1`, `scripts/coverage-stability.ps1`, `coverage.runsettings`, `Directory.Build.targets`, `BannedSymbols.txt` ([scripts README](../../scripts/README.md)).

## Related ADRs

[ADR 0004](0004-quarantine-failing-tests-with-a-trait.md), [ADR 0006](0006-run-quality-gates-locally.md), [ADR 0007](0007-infrastructure-code-is-tested-like-product-code.md), [ADR 0011](0011-pre-push-gate-drives-the-robot.md).

## Related Findings

[Real-clock test stalled by parallel tests](../../knowledge/root-causes/real-clock-test-stalled-by-parallel-tests.md), the cadence test the stability check watches.

## Related Root Causes

None.
