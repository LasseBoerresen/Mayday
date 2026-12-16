# C# coverage ratchet against the merge-base (MAY-60)

## Problem

The gate ran the tests but could not tell which code they ran. A change could add C# with no test, and a deleted test or assertion could leave old code untested, without the gate noticing. `coverlet.collector` was referenced by every test project, but nothing collected or read coverage. The earlier plan, a thresholds file raised by hand, had no owner ([MAY-60: Need: no change lowers C# coverage or leaves the C# it changes uncovered](https://linear.app/mayday-robot/issue/MAY-60)).

## Solution

Eight pull requests, merged 2026-12-08 to 2026-12-16, following the [design](../../docs/designs/may-60-coverage-ratchet.md):

- **PR #81, design.** The ratchet against `git merge-base HEAD origin/master`, every rejected option, and [ADR 0018](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md).
- **PRs #82 and #83, Ellie's tests in the gate** ([MAY-117: Need: Ellie's tests run in the gate](https://linear.app/mayday-robot/issue/MAY-117)), so coverage measures Ellie too.
  - #82 quarantined Ellie's two work-in-progress tests and deleted a commented-out one.
  - #83 added Ellie's tests to the gate.
- **PR #84, report** ([MAY-118: Need: pre-push reports C# coverage](https://linear.app/mayday-robot/issue/MAY-118)).
  - `[ExcludeFromCodeCoverage]` fails the build (BannedApiAnalyzers, RS0030 as an error).
  - The pre-push gate collects coverage from every run that is not quarantined and prints covered and coverable lines per production project, for the hardware-free set and the merged set.
  - `scripts/coverage-stability.ps1` checks that hardware-free coverage is stable enough to enforce.
- **PR #85, comparison, report only** ([MAY-119: Need: pre-push fails on uncovered changed C# or a coverage drop](https://linear.app/mayday-robot/issue/MAY-119)).
  - `quality-gates/coverage-ratchet.ps1` compares the branch with a baseline measured in a temporary worktree at the merge-base and cached under the git common dir.
  - Violation kinds: uncovered changed lines (merged set), dropped lines (hardware-free set), lines no longer coverable, unmeasured projects, and a changed coverlet version.
  - A test checks that the gate reports coverage after the script tests.
- **PR #86, exemptions.** `coverage-exemptions.txt` lists the three files the gate cannot run (the two `Program.cs` files and the Dynamixel native interop), each with its reason. The list can only shrink.
- **PR #87, fixes from #85's review, which merged before they were pushed.**
  - The branch diff is read with fixed `a/` and `b/` prefixes whatever `diff.noprefix` or `diff.mnemonicPrefix` says, and a failing `git diff` throws instead of reporting no changed line.
  - The design and ADR record the owner's decision on an unavailable baseline.
- **PR #88, enforce.**
  - `pre-push.ps1` runs the gate with `-CoverageMode Enforce`.
  - The gate remembers an Enforce pass apart from a Report pass, so a hand run in Report mode cannot let the next push skip the ratchet.
  - CLAUDE.md, the READMEs, ADR 0018 and the index say pre-push enforces.

Evidence for the switch: 25 hardware-free Release runs on master `b8d016f`, with coverage from every project, no line flipping between covered and uncovered, and the real-clock cadence test green in all 25. After the merge, a scratch branch with an uncovered method in `Generic/TimeSpanExtensions.cs` was pushed: every other gate step passed, the ratchet reported its two lines as uncovered changed lines, and the push was rejected.

## Decisions Made

- [ADR 0018](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md): compare against the merge-base instead of a stored threshold; 100% of changed lines; no drop of hardware-free coverage; coverage only in the pre-push gate; one `coverage.runsettings` with no exclusions; the attribute banned in the compiler.
- An unavailable merge-base baseline (a merge-base test that fails twice, or a merge-base that does not build) warns loudly and never fails a push, in Report and in Enforce. No drop and coverability are skipped; changed lines and unmeasured projects are still enforced. Owner decision during MAY-119: a fix for a broken merge-base is pushed against that same merge-base, and `--no-verify` is not allowed.
- Exemptions are a committed file that can only shrink; adding an entry is a Critical pull request.
- Enforcing waited for the stability evidence above instead of starting with the comparison.

## Tradeoffs

- A push that changes code now costs a coverage collection on every run and, on a new merge-base, a baseline measurement in a temporary worktree. The baseline cache keeps repeat pushes on one merge-base cheap.
- Strict diff coverage counts moved and extracted lines as changed, so moving old uncovered code needs a `test:` commit first.
- With an unavailable baseline a drop can slip through one push; the owner preferred that to a push that cannot pass.
- Coverage is per line, not per branch, and only for C#; scripts stay covered by their Pester tests alone.

## Follow-up Work

- Two cosmetic findings from #88's final review: `GivenCoverageReportPrintsUncoveredLines_WhenRun_ThenThePushStillPasses` and two comments in `scripts/Tests/Gate.Tests.ps1` still say the push passes where they mean a Report-mode run, and the doc-comment line 10 of `scripts/gate.ps1` is longer than 120 characters.
- DynamixelTests' test host crashed once during a pre-push run of #88, aborting the hardware-free run; the retry passed unchanged. The cause is not confirmed.

## Related ADRs

- [ADR 0018: A C# coverage ratchet against the merge-base](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md)
- [ADR 0011: The pre-push gate drives the robot](../../docs/adr/0011-pre-push-gate-drives-the-robot.md)
- [ADR 0006: Run quality gates locally](../../docs/adr/0006-run-quality-gates-locally.md)
- [ADR 0007: Infrastructure code is tested like product code](../../docs/adr/0007-infrastructure-code-is-tested-like-product-code.md)

## Related Findings

None recorded.

## Related Root Causes

- [Real-clock test stalled by parallel tests](../root-causes/real-clock-test-stalled-by-parallel-tests.md): the cadence test the stability check watches.

## Related Lessons Learned

- [A ratchet that reads C# by pattern has a long tail of bypasses](../lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md): why `[ExcludeFromCodeCoverage]` is banned in the compiler instead of by a script.
