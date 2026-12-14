# No change lowers C# coverage or leaves the C# it changes uncovered

*   **Author:** LB
*   **Status:** Approved
*   **Date:** 2026-12-06
*   **Issue:** [MAY-60: Need: no change lowers C# coverage or leaves the C# it changes uncovered](https://linear.app/mayday-robot/issue/MAY-60), split into
    [MAY-117: Need: Ellie's tests run in the gate](https://linear.app/mayday-robot/issue/MAY-117),
    [MAY-118: Need: pre-push reports C# coverage](https://linear.app/mayday-robot/issue/MAY-118) and
    [MAY-119: Need: pre-push fails on uncovered changed C# or a coverage drop](https://linear.app/mayday-robot/issue/MAY-119)
*   **Vision:** [Changes are fast and safe](https://github.com/LasseBoerresen/Mayday/blob/master/VISION.md#changes-are-fast-and-safe), project gap 1

--------------------------------------------------------------------------------

## Overview

The owner and agents change the robots often, and the gate is what stops a
mistake before it reaches the robot or the owner's review. The gate runs the
tests, but it cannot tell which code the tests run. New code can arrive with
no test at all, and a deleted or weakened test can leave old code untested,
without the gate noticing.

This design makes the pre-push gate measure which lines of C# the tests run,
and compare the branch with the commit it started from on `origin/master`
(its merge-base). The comparison follows one rule:

> After the branch, every uncovered line was already uncovered at the
> merge-base and is unchanged since.

The rule has two halves:

*   **Diff coverage:** every line the branch adds or changes is covered.
*   **No drop:** an unchanged line that was covered stays covered.

There is no stored threshold to maintain. The merge-base is the baseline, so
coverage can only go up, and nobody raises a number by hand. Old untested
code costs nothing until someone changes it.

The work arrives in three steps:

1.  Ellie's tests join the gate, so Ellie code is measured too.
2.  Pre-push reports coverage without failing on it, until measurements show
    coverage is stable.
3.  Pre-push enforces the rule.

## The Problem

1.  **Coverage is not measured.** `coverlet.collector` is referenced in
    `TestSupport/TestProject.props`, but nothing collects or reads coverage. A
    change can add a whole class with no test and pass the gate.
2.  **Weakening is only partly guarded.** The quarantine ratchet stops a push
    that quarantines or skips an existing test. It does not see a deleted
    test, a deleted assertion, or a test that no longer reaches the code it
    used to cover. [ADR 0011](../adr/0011-pre-push-gate-drives-the-robot.md)
    leaves deleted tests to review.
3.  **Ellie is not gated.** `Ellie/EllieMainTests` is outside the gate
    because it was thought to start physical devices. Its README and code say
    it mocks the driver and touches no hardware. Two of its three active tests
    fail, and a fourth is commented out with no reason.
4.  **The earlier plan does not fit.** The [gating task
    summary](../../knowledge/task-summaries/pr-gating-and-test-baseline.md) planned
    a committed thresholds file raised by hand. The owner sees no value in
    raising it by hand. A gate cannot raise it either: the pre-push hook cannot
    add a commit to the push it is checking.

Coverage is a floor, not proof of reliability. It shows that a line ran, not
that a test checked what it did: a test with no assertion covers as much as a
good one. Outside-in, test-first work and review stay the main protection.
Mutation testing is the planned later step that measures whether tests check
anything.

## Goals

*   **Changed C# is covered.** A push fails when a C# line it adds or changes
    in production code is not run by any passing test. All changed lines must
    be covered, with no slack: a line no test can reach is a reason to delete
    it. Moved and extracted lines count as changed. Production code means
    every non-test project in `Mayday.sln`, `TestSupport` included, because
    every test depends on it and `TestSupportTests` already tests it.
*   **Covered C# stays covered.** A push fails when an unchanged line in
    production code that hardware-free tests covered at the merge-base is no
    longer covered.
*   **No number to maintain.** The baseline is computed from the merge-base.
    Nothing is stored in the repository, and nobody raises a threshold.
*   **No quiet way out.** The usual ways to hide code from coverage fail the
    push:
    *   `[ExcludeFromCodeCoverage]`;
    *   a runsettings exclusion;
    *   a test project that stops collecting coverage;
    *   a project no test loads.
    The only exemptions are a committed list of three files, and the list can
    only shrink. Adding an entry takes a Critical PR, and that is the only
    override, even for an urgent fix. There is no one-push exception.
*   **Like is compared with like.** Coverage from one configuration (Debug or
    Release) and test set is never compared with another's.
*   **A failure says what to do.** It names the files and lines, the baseline
    it compared against, and where the full report is.
*   **Ellie is measured.** Ellie's tests run in the gate, with the two
    failing ones quarantined.
*   **Blocking starts only after measurement.** Pre-push first reports
    coverage without failing on it. Blocking starts once 25 scripted,
    hardware-free, instrumented runs in a row show no line flipping between
    covered and uncovered, and the real-clock cadence test stays green in
    all of them. These runs need no robot. Physical coverage stability is
    watched over normal pushes, and the exit condition does not wait for it.

## Non-Goals

*   **Reaching full coverage now.** Old uncovered code stays uncovered until
    someone changes it.
*   **Coverage at the end of each Claude Code turn (the Stop hook).** v1 runs
    coverage at pre-push only. No drop at Stop is a later step, added only if
    the measured timings allow it.
*   **PowerShell coverage.** It moves to [MAY-116: Need: a PowerShell change
    fails the gate when it leaves changed lines uncovered or drops coverage](https://linear.app/mayday-robot/issue/MAY-116).
*   **Branch coverage rules.** v1 compares lines only. Decision branches
    (each way an `if` or `switch` can go) come later, once line coverage
    proves stable.
*   **Physical coverage in no drop.** A line that only physical tests cover
    can lose its coverage without failing the push. Review catches that, as
    ADR 0011 already accepts for deleted tests. Physical coverage still counts
    for diff coverage.
*   **Mutation testing.** A later issue (Stryker.NET with `--since`). It must
    filter out physical tests by the `Tier` trait, never by environment,
    because user secrets override the environment.
*   **Shrinking the exemptions.** Moving `Program.cs` logic into testable
    factories is later work. This design only records how to do it.
*   **Coverage of shell hooks, `ci.yml`, JSON and props files.** No tool
    measures them.
*   **The optional GitHub workflow.** `ci.yml` does not get the coverage step
    in v1.

## Open Questions

None. All questions from the brief and drafting are decided above.

## Critical User Journeys (CUJs)

### CUJ 1: A change with tests passes

*   **Given**: a branch that adds a method and a unit test that runs every
    line of it, and changes nothing else.
*   **When**: the owner or an agent pushes.
*   **Then**: the pre-push gate runs as today, then prints a coverage summary
    with 0 uncovered changed lines and 0 dropped lines, and the push goes
    through.

### CUJ 2: A change without tests fails and says where

*   **Given**: the enforcing phase, and a branch that adds a method no test
    calls.
*   **When**: the branch is pushed.
*   **Then**: the push fails. The last lines of the output list each
    uncovered line as `path:line`, the count, the merge-base it compared
    against, and the path of the full report. After a test is added, the next
    push passes.

### CUJ 3: Deleting a test fails the push

*   **Given**: the enforcing phase, and a branch that deletes the only
    hardware-free test of an unchanged method.
*   **When**: the branch is pushed.
*   **Then**: the push fails and lists the method's lines as dropped, covered
    at the merge-base and uncovered now.

### CUJ 4: Moving uncovered code needs a test first

*   **Given**: the enforcing phase, and a refactoring that moves an old,
    uncovered method into another class.
*   **When**: the branch is pushed.
*   **Then**: the push fails on the moved lines. The way through is a `test:`
    commit that covers the method before the refactoring commit that moves
    it.

### CUJ 5: The first push after master moves measures the baseline

*   **Given**: `origin/master` has new commits, and the branch was rebased
    onto them.
*   **When**: the branch is pushed.
*   **Then**: the gate checks out the new merge-base into a temporary
    worktree, builds it, runs its hardware-free tests with coverage, without
    the robot, and caches the result. The gate prints that it is doing so.
    Later pushes on the same merge-base reuse the cache.

### CUJ 6: The report-only phase never fails a push on coverage

*   **Given**: the report-only phase, and any of the branches from CUJ 2 to 4.
*   **When**: the branch is pushed.
*   **Then**: the same summary and report are produced, marked report-only,
    and the push goes through.

## Technical Plan (Architecture)

### Measured facts

A spike on this repository (Debug, hardware-free filter) checked the tool
facts the brief left open:

*   `coverlet.collector` 6.0.4 writes its JSON format through a runsettings
    file. `--collect` with inline settings on the command line is rejected.
    The JSON gives hits per line, grouped by assembly, then file (absolute
    path), class and method, with branches listed separately.
*   A run reports every production assembly the test project references,
    even lines no test ran (0 hits). One `MaydayTests` run reported
    `Dynamixel.dll`, `Generic.dll`, `Mayday.dll` (`Program.cs` included),
    `RobotDomain.dll` and `TestSupport.dll`. So coverage from all test
    projects must be merged: one project's report shows another project's code
    as uncovered.
*   Coverage added about 3 s to `MaydayTests` (6 s to 9 s, 235 tests) and
    nothing measurable to `GenericTests`.
*   The repository has no `global.json`, and the machine has SDKs 9.0, 10.0
    and 11.0 RC. Today's builds use the 11.0 RC.

### Where coverage runs

Coverage runs only in the pre-push gate (`gate.ps1 -Physical`, Release),
inside the run loop that already exists. That loop runs each test project's
hardware-free tests, then its quarantined hardware-free tests, then each
physical test method in a process of its own. The gate collects coverage only
from the runs that are not quarantined. Any failing test in those runs
already fails the gate, so a coverage result is only ever used from runs that
passed.

Two coverage sets come out of one branch measurement:

*   **Hardware-free:** the union of the "hardware-free tests in each project"
    runs. Used for no drop.
*   **Merged:** the hardware-free set plus every physical method run. Used for
    diff coverage.

```mermaid
flowchart TD
  Runs["Pre-push test runs<br/>(existing loop, Release)"] -->|not quarantined| Raw["coverlet JSON per run"]
  Raw --> Norm["Normalize: repo-relative paths,<br/>line -> covered"]
  Norm --> HF["Branch hardware-free set"]
  Norm --> Merged["Branch merged set<br/>(hardware-free + physical)"]
  Base["Merge-base hardware-free set<br/>(cache, or temporary worktree)"] --> Compare
  Diff["Changed-line map<br/>git diff -M -U0 merge-base"] --> Compare
  Exempt["Exemption list"] --> Compare
  HF --> Compare["Compare"]
  Merged --> Compare
  Compare --> Report["Report file + summary<br/>report-only: print; enforcing: fail"]
```

### The comparison

The comparison is a pure function: data in, a list of violations out. It reads
no files and runs no tools. Its inputs:

*   the merge-base's hardware-free set;
*   the branch's hardware-free and merged sets;
*   the changed-line map;
*   the exemption list;
*   the production projects and their files.

It reports four kinds of violation:

| Violation | Meaning |
|---|---|
| **Uncovered changed line** | A line the branch added or changed is coverable in the merged set and covered by no run. |
| **Dropped line** | An unchanged line that was covered in the merge-base's hardware-free set is coverable but uncovered in the branch's hardware-free set. |
| **Line no longer coverable** | An unchanged line that was coverable at the merge-base is no longer coverable on the branch. This catches code hidden from the tool by any means. |
| **Unmeasured project** | The branch changes a `.cs` file in a production project whose assembly appears in no report. |

Files on the exemption list are skipped for the first three. A file that is
absent from the reports while its assembly is present has no coverable lines,
for example a file with only an interface, and is not a violation.

**Changed lines** come from `git diff -M -U0 <merge-base>` against the working
tree, plus every line of untracked files. The pre-push gate already measures
the working tree, not the commit
([ADR 0011](../adr/0011-pre-push-gate-drives-the-robot.md)). `-M` follows
renamed files, so their unchanged lines keep their identity. From the hunk
headers the line map computes two things for each branch file: which lines
are new, and, for each unchanged line, its line number at the merge-base.
Moved code shows as added and counts as changed (strict, as decided).

**Production projects** are the projects in `Mayday.sln` that are not test
projects. Test projects are recognised the way `scripts/Tests/TestProjects.Tests.ps1`
already does it. Today that list is `Generic`, `RobotDomain`, `Dynamixel`,
`Mayday/Mayday`, `TestSupport` and `Ellie/EllieMain`.

### Measuring the merge-base

The baseline is the merge-base's hardware-free set, measured in Release, the
configuration the pre-push gate uses. The gate finds it with `git merge-base
HEAD origin/master`, as the quarantine ratchet does. It never fetches, and
it fails with "fetch origin first" when there is no merge-base.

On a cache miss the gate:

1.  checks the merge-base out into a temporary worktree (`git worktree add
    --detach`) under the system temp folder, outside the repository. Inside
    the repository, MSBuild would walk up from the worktree and import the
    main checkout's `Directory.Build.targets` into a merge-base that has
    none;
2.  builds it in Release;
3.  runs the hardware-free, non-quarantined tests of each test project in
    the branch's gate list that exists at the merge-base. It uses the
    branch's runsettings and normalization, never the merge-base's, so a change
    to the coverage tooling cannot skew the comparison. The coverlet collector
    itself comes from each test project's package reference, so the
    merge-base is measured with its own coverlet version. The gate reads the
    version each gated test project actually resolved, from its
    `obj/project.assets.json` after the build, on both trees, so a version
    set in a single `.csproj` is seen too. The merge-base's versions are
    stored in the cache entry, so a cache hit compares them without building
    the merge-base again. When any of them differ, the two measurements are
    not alike, and the gate fails closed, unless the only lines the branch
    changes are `coverlet.collector` version lines in
    `TestSupport/TestProject.props` or a test `.csproj`. Any other change, a
    `<Compile Remove>` included, fails. A coverlet upgrade therefore lands in
    a PR of its own, with nothing for the skipped checks to miss. For that PR
    the gate checks diff coverage only and says that no drop and the
    coverability check were skipped. Like every violation, this failure stops
    the push only in `Enforce` mode; in `Report` mode it is printed with the
    others. Changing the coverlet version is a Critical change in CLAUDE.md's
    risk list;
4.  normalizes the result against the worktree's root, writes it to the cache
    and removes the worktree, also on failure.

No robot run ever measures the merge-base, so the clear-to-move consent is not
stretched to code nobody is pushing.

**When a merge-base test fails** (owner decision: retry once, then fail
closed). The merge-base is `origin/master`'s code, which passed its own gate,
but a timing-sensitive test can still fail in one run. When a merge-base
test project's run has a failing test, the gate runs that project once more.
If the second run passes, its coverage is used. If it fails again, the gate
reports "baseline unavailable: <test> fails twice at the merge-base
<commit>". It never compares against a baseline from a failing run, and
caches nothing. Like every violation, this stops the push only in `Enforce`
mode. In `Report` mode the gate prints it, skips the no-drop and
coverability checks, still reports the uncovered changed lines, and passes. One flake costs one extra project run. A test that fails often
on master blocks pushes until it is fixed or quarantined, which is the signal
that it needs fixing.

> **Superseded during implementation (owner decision, MAY-119, 2026-12-14):
> degrade, never block.** An unavailable baseline (a merge-base test that fails
> twice, or a merge-base that does not build) is a warning in both modes, never
> a violation: no drop and coverability are skipped, while diff coverage and
> unmeasured projects are still enforced. Failing closed would block the fix
> itself, because a fix for a broken merge-base is pushed against that same
> merge-base and `--no-verify` is not allowed.

Rejected options: failing closed on the first failure, which blocks a push
for every single flake; and using a failing run's coverage anyway, which can
blame the branch for a drop the failing test caused.

### Keys and caching

A baseline is only comparable to a branch measurement with the same key:

*   merge-base commit;
*   configuration (Release);
*   test filter;
*   .NET SDK version (`dotnet --version`);
*   a hash of the runsettings and the coverage scripts;
*   the list of gated test projects.

The cache lives in `<git common dir>/coverage-baseline/<key>.json`, so every
worktree shares it, as `review-pr.ps1` already does with its state. Entries
are written to a temporary file and then renamed, so a cancelled push never
leaves half an entry. Every report prints the key and says whether the
baseline was cached or measured.

The remembered pass (`gate.ps1` skips when the working-tree fingerprint is
unchanged) would skip the comparison after `origin/master` moves. The
physical pass records the merge-base next to the fingerprint, so a new
merge-base reruns the gate.

**Which .NET SDK builds** (owner decision: no pin, key only). The SDK
version is part of the key, because a new SDK can compile the same code to
different lines. No `global.json` is added, and builds keep using the newest
SDK on the machine (an 11.0 RC preview today). The merge-base and the branch
are built by the same SDK in the same push, so they stay comparable. An SDK
update only makes the cached baseline stale, and the next push measures it
again: time, not correctness.

Rejected options: pinning to the installed 10.0 SDK, which moves the build
off 11.0 RC as a change of its own; and pinning to the 11.0 RC, which pins a
preview that will be replaced.

### Closing the quiet ways out

| Way out | Guard |
|---|---|
| A runsettings exclusion (`Exclude`, `ExcludeByFile`, `ExcludeByAttribute`) | One committed `coverage.runsettings`, passed explicitly by the gate. A Pester test fails when it holds any exclusion setting. |
| A test project that stops collecting | The gate passes the collector itself. A test project without `coverlet.collector` produces no report, and its code shows as an unmeasured project. |
| A project no test loads | Unmeasured project violation. |
| Hiding unchanged code from the tool | Line-no-longer-coverable violation. |
| `[ExcludeFromCodeCoverage]` on new code | See the decision below. coverlet always honours this attribute, and new lines it hides are not coverable, so the comparison cannot see them. |
| Changing the coverlet version, which makes the baseline incomparable | The gate fails closed when any gated test project resolves a different coverlet version than at the merge-base, unless the branch changes nothing but `coverlet.collector` version lines. A coverlet upgrade is a Critical change in CLAUDE.md's risk list. |
| Growing the exemption list | The gate prints every entry added since the merge-base. Adding one is a Critical change in CLAUDE.md's risk list, and the reviewer checks it. An entry that names a missing file fails the gate. |

**How `[ExcludeFromCodeCoverage]` is stopped** (owner decision: in the
compiler). A new root `Directory.Build.targets`, which MSBuild imports into
every project, adds the `Microsoft.CodeAnalysis.BannedApiAnalyzers` package
and a root `BannedSymbols.txt` that lists
`T:System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute` with
the reason. Its diagnostic, RS0030, is only a warning by default, and not every
project treats warnings as errors. So the same file adds RS0030 to
`WarningsAsErrors`. `Directory.Build.props` and `.editorconfig` stay
unchanged, because `quality-gates/Tests/Wiring.Tests.ps1` requires them to
equal the portable complexity gate's `install/` templates.
Any use then fails the build, in the IDE too, under a full name, an alias or
any `using`, because the compiler resolves the symbol. No file uses the
attribute today. The new package makes that PR High risk. Removing the ban
later loosens a gate, which is Critical.

Rejected options: checking the tool's output only, which cannot see new code
the attribute hides; and a Pester text search, which misses variants, as the
[ratchet
lesson](../../knowledge/lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md)
records.

### Exemption list

`coverage-exemptions.txt` at the repository root, one repo-relative path per
line, each followed by a comment with its reason and how to shrink it:

*   `Mayday/Mayday/Program.cs`: the gate never runs the executable. Shrink by
    moving its logic into a factory a test can call with a mock driver.
*   `Ellie/EllieMain/Program.cs`: the same.
*   `Dynamixel/LowLevelCommunicationBusNativeInterop.cs`: native calls into
    the Dynamixel SDK. Shrink by keeping only `extern` declarations in it.

Code that only manual tests reach is not exempt (owner decision). Today that
is 27 of the 104 coverable lines in `TestSupport/HumanPrompt.cs`, mostly the
code that opens the real PowerShell window (`OpenPowerShellWindow`,
`ProcessPromptWindow`). Those lines are uncovered at the merge-base too, so
they fail nothing until someone changes them. A change to them then needs a
test, or a Critical PR that adds an exemption.

### Report-only, then enforcing

The gate takes `-CoverageMode Report|Enforce`, and `pre-push.ps1` passes
`Report` until the enforcing PR changes it. In report mode the violations are
printed and written to the report, marked report-only, and the step passes.

`scripts/coverage-stability.ps1` checks the exit condition. It runs the
hardware-free tests with coverage 25 times in Release, without the robot,
then lists every line that was covered in some runs and not in others. It
also reports whether the real-clock cadence test passed in every run.
Enforcing starts when it reports no such line and 25 green cadence runs.

### Report

The coverage step writes the full report to
`<git dir>/gate-results/coverage/report.txt`. Its last printed lines are a
fixed summary:

*   the mode (report-only or enforcing);
*   the key, and whether the baseline was cached or measured;
*   the count of each violation kind;
*   up to 20 `path:line` entries, with each line's violation kind;
*   the report path.

A dropped line also names the merge-base test run that covered it.

### Where the code lives

*   **`quality-gates/coverage-ratchet.ps1`:** the pure comparison and line
    map. It has no Mayday paths, like the complexity gate next to it.
*   **`scripts/coverage.ps1`:** the Mayday-specific measuring and baseline
    work: reading coverlet JSON, normalizing and merging, the production
    project list, the temporary worktree, the cache. It is dot-sourced by
    `gate.ps1`.
*   **`gate.ps1`:** gains only a `CoverageCommand` seam, the way
    `RatchetCommand` is wired, and passes a coverage folder to
    `TestRunCommand`. Its 377 lines do not grow by the logic.

## Alternatives Considered

### Alternative A: A committed thresholds file raised by hand

The earlier plan in the [gating task
summary](../../knowledge/task-summaries/pr-gating-and-test-baseline.md): a file
holds the minimum coverage per project, and the owner raises it.

*   **Pros**: Simple to build. One number per project is easy to read.
*   **Cons**: The owner does the raising, and coverage can fall back to the
    number between raises. A percentage also has the problems of Alternative C.
*   **Reason for Rejection**: The owner sees no value in raising it by hand.
    The merge-base as baseline raises the bar on every merge, with no file.

### Alternative B: A stored number the gate raises itself

The gate writes the new coverage into a committed file whenever it rises.

*   **Pros**: No manual raising.
*   **Cons**: The pre-push hook cannot add a commit to the push it checks. The
    raise would have to happen at the end of a turn and be committed with the
    code, and a forgotten commit leaves the file stale. Parallel branches
    conflict on the file at every rebase.
*   **Reason for Rejection**: The merge-base gives the same ratchet without a
    file, a commit or merge conflicts.

### Alternative C: A global or per-file percentage

The gate fails when the solution's or a file's coverage percentage falls.

*   **Pros**: One trend number. Common in other projects.
*   **Cons**: Deleting covered code lowers the percentage and fails a correct
    change. Adding easily covered code raises it and hides a new gap. It
    cannot say which lines to test.
*   **Reason for Rejection**: Line-level rules fail only on real gaps and name
    the lines.

### Alternative D: Diff coverage alone

Only lines the branch changes must be covered. Nothing is compared with
the merge-base.

*   **Pros**: No baseline to measure, no cache, no temporary worktree. The
    simplest version that blocks new untested code.
*   **Cons**: It cannot see old lines losing coverage when a test or an
    assertion's code path is deleted, because those lines did not change.
    That is the gap the quarantine ratchet already leaves open.
*   **Reason for Rejection**: The owner wants "covered code stays covered" as
    well. Closing the deleted-test gap is the strongest reason for this work.

### Alternative E: Comparing with the tip of `origin/master`

Use `origin/master` as it is now, not the commit the branch started from.

*   **Pros**: One baseline for all branches, measured once per master commit.
*   **Cons**: Every commit on master since the branch started shows up as a
    difference the branch is blamed for.
*   **Reason for Rejection**: The merge-base compares the branch only with its
    own starting point, as the quarantine ratchet already does.

### Alternative F: Physical coverage in no drop

The merge-base is measured on the robot too, so a line only physical tests
cover cannot lose its coverage unnoticed.

*   **Pros**: Closes the last gap in no drop.
*   **Cons**: A second robot run on code nobody is pushing, whenever master
    moves. Physical timing makes coverage flaky, and a flake on master's side
    would block unrelated pushes. It is unclear whether the clear-to-move
    consent covers that run. A cache by tree hash would miss often.
*   **Reason for Rejection**: The owner chose hardware-free no drop. Review
    covers physical-only lines, as [ADR
    0011](../adr/0011-pre-push-gate-drives-the-robot.md) already accepts for
    deleted tests.

### Alternative G: Coverage at the end of every turn (Stop hook) in v1

*   **Pros**: An agent finds a drop in the same turn it caused it.
*   **Cons**: A cold baseline build at Stop takes minutes. The Stop hook gives
    up after 600 s, and the turn then ends unchecked. It adds time to every
    turn. Blocking diff coverage at Stop would fail every turn that adds
    hardware-only code.
*   **Reason for Rejection**: Pre-push only in v1. No drop at Stop is added
    later if the measured timings allow it.

### Alternative H: Blocking from the first PR

Enforce the rule in the same PR that starts measuring.

*   **Pros**: Protection arrives one PR earlier.
*   **Cons**: Flakiness and the effect of instrumentation on timing tests are
    unknown. Each failed pre-push retry drives the robot again.
*   **Reason for Rejection**: Report-only first, until 25 scripted
    hardware-free runs show no flipping line and a green cadence test.

### Alternative I: Matching moved code by its text

A line whose text matches an uncovered line on master counts as unchanged, so
moving old code needs no new test.

*   **Pros**: Refactoring old, uncovered code stays free.
*   **Cons**: More code to build and test. Copying old uncovered lines would
    hide new code. A line that changes slightly while moving still counts as
    new.
*   **Reason for Rejection**: Strict in v1. The way through is a `test:`
    commit before the refactoring. Text matching is the fallback if
    refactors actually get blocked.

### Alternative J: Nothing exempt

Every file follows the rule, `Program.cs` and the native interop included.

*   **Pros**: No list to guard.
*   **Cons**: The gate never runs the executables, and the interop calls a
    native SDK. Every edit to those files would fail until they are
    restructured.
*   **Reason for Rejection**: Three files are exempt for now, on a list that
    can only shrink. Each entry says how to shrink it.

### Alternative K: Slack on changed lines (for example 90%)

*   **Pros**: Fewer tests forced for defensive code that "cannot happen".
*   **Cons**: The hard 10% is left untested every time, and an agent learns
    that.
*   **Reason for Rejection**: 100% of changed lines. A line no test can reach
    is a reason to delete it.

### Alternative L: A separate override for urgent fixes

A documented one-push exception the owner approves in chat.

*   **Pros**: An urgent safety fix is never held up by coverage.
*   **Cons**: A second way around the rule, which leaves no trace in the
    repository.
*   **Reason for Rejection**: Adding an exemption entry in a Critical PR is the
    only override, and it leaves a trace.

### Alternative M: Python `diff-cover`

*   **Pros**: A ready tool for diff coverage on Cobertura reports.
*   **Cons**: It does only diff coverage, not no drop or the coverability
    checks, so custom code is needed anyway. It adds Python to a toolchain of
    PowerShell and .NET.
*   **Reason for Rejection**: One tested PowerShell comparison does all four
    checks.

### Alternative N: Failing closed on the first merge-base test failure, or using its coverage anyway

*   **Pros**: Failing closed never compares with a doubtful baseline. Using
    the coverage anyway never blocks.
*   **Cons**: Failing closed blocks a push for every single flake on master.
    Using the coverage anyway can blame the branch for lines only the failing
    test covered.
*   **Reason for Rejection**: Retry once, then fail closed (superseded: an
    unavailable baseline now warns and never blocks, see When a merge-base test
    fails).

### Alternative O: Pinning the .NET SDK

Add a `global.json` with the 10.0 SDK, or with the 11.0 RC used today.

*   **Pros**: Repeatable builds, and a coverage key that changes only when
    the pin does.
*   **Cons**: Pinning 10.0 moves the build off 11.0 RC, a change of its own.
    Pinning the RC pins a preview that will be replaced.
*   **Reason for Rejection**: No pin. The SDK version is in the key, so an
    update costs one baseline measurement, not correctness.

### Alternative P: Stopping `[ExcludeFromCodeCoverage]` without the compiler

Rely on the tool's output, or have a Pester test search the C# files for the
attribute.

*   **Pros**: No new package.
*   **Cons**: The tool's output cannot see new code the attribute hides. A text
    search misses full names, aliases and `using` tricks ([ratchet
    lesson](../../knowledge/lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md)).
*   **Reason for Rejection**: Banned in the compiler with BannedApiAnalyzers,
    at error severity.

### Alternative Q: PowerShell and mutation testing in this issue

*   **Pros**: One design for all code and for test quality.
*   **Cons**: Pester measures only code in its own process, and the script
    tests run the scripts in child processes, so it would read about 0%.
    Stryker is a different tool, far slower, and must never run physical
    tests.
*   **Reason for Rejection**: PowerShell moves to
    [MAY-116](https://linear.app/mayday-robot/issue/MAY-116). Stryker is a
    later issue. The changed-line map is reusable for Stryker's `--since`.

--------------------------------------------------------------------------------

## Non-Functional Requirements

*   **Safety:** measuring the merge-base never drives the robot. The
    guard is the test filter: the temporary worktree runs only
    `Quarantine!=true&Tier!=Physical&Tier!=Manual` tests, the gate's own
    hardware-free filter, and `PhysicalRobotFact` and
    `PhysicalRobotTheory` attach their `Tier=Physical` trait themselves. The gate also sets
    `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE=False`, but only as a fallback: the
    operator's user secrets override the environment, and before a push they
    say `True`. The stability script uses the same filter. Mutation testing,
    when it comes, filters by trait the same way.
*   **Run time:** coverage added about 3 s to `MaydayTests` in the spike. Each
    physical method runs in its own process, so instrumentation is paid once
    per method; the report-only phase measures it. A baseline cache miss adds
    one Release build and one hardware-free test run of the merge-base,
    roughly the length of today's hardware-free gate. A retry adds one project
    run.
*   **Real-time behaviour:** `SingleHit` keeps the counters cheap.
    The stability script's 25 runs must show the cadence test still green
    under instrumentation before enforcing starts.
*   **Rollback:** enforcing is one value, `-CoverageMode Enforce`, passed by
    `scripts/pre-push.ps1`. Reverting that commit returns to report-only.
    Reverting it is a Critical change, because it loosens the gate.

--------------------------------------------------------------------------------

### Additional Resources

*   The MAY-60 brainstorm and its Goldfish review (a concepts brief, not
    committed), which this design starts from.
*   [ADR 0004](../adr/0004-quarantine-failing-tests-with-a-trait.md),
    [ADR 0006](../adr/0006-run-quality-gates-locally.md),
    [ADR 0007](../adr/0007-infrastructure-code-is-tested-like-product-code.md),
    [ADR 0011](../adr/0011-pre-push-gate-drives-the-robot.md).
*   [Gating task summary](../../knowledge/task-summaries/pr-gating-and-test-baseline.md),
    [ratchet lesson](../../knowledge/lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md),
    [real-clock cadence root cause](../../knowledge/root-causes/real-clock-test-stalled-by-parallel-tests.md).

### Future Improvements

*   **No drop at Stop**, if the report-only timings allow it.
*   **Decision-branch rules**, once line coverage is stable.
*   **Shrinking the exemptions**: `Program.cs` logic into factories, the
    interop file down to `extern` declarations.
*   **Matching moved code by text**, if strict moves block refactoring.
*   **PowerShell coverage**:
    [MAY-116](https://linear.app/mayday-robot/issue/MAY-116).
*   **Mutation testing** with Stryker.NET `--since`, reusing the changed-line
    map.

--------------------------------------------------------------------------------

## Detailed Implementation Plan

The work lands as five pull requests, in this order. Each PR says `Fixes` or
`Part of` its child issue. Commits inside a PR follow CLAUDE.md: one intent
each, refactoring before the behaviour it enables, tests and docs with the
behaviour.

| PR | Issue | Risk (criteria) | Contents |
|---|---|---|---|
| 1 | MAY-117 | Critical (quarantines existing tests) | Quarantine Ellie's two failing tests; delete the commented-out test. |
| 2 | MAY-117 | High (changes a rule in CLAUDE.md; changes what the gate runs) | Ellie's tests join the gate. |
| 3 | MAY-118 | High (adds a package; new ADR; new CLAUDE.md rules) | Compiler ban, ADR 0018, coverage collection and report, stability script. |
| 4 | MAY-119 | Medium (behaviour, report-only) | The comparison, the merge-base baseline, violations reported. |
| 5 | MAY-119 | High (changes what the gate blocks on) | Enforcing, after MAY-118's exit condition holds. |

This design document lands before PR 1, in a documentation PR of its own
(Low), as `docs/designs/may-60-coverage-ratchet.md`, with a row in
`docs/designs/README.md`.

### PR 1: quarantine Ellie's failing tests (MAY-117, Critical)

Must merge before PR 2: once Ellie is gated, the quarantine ratchet refuses
a quarantine of tests that exist on master.

#### 1. `Ellie/EllieMainTests/EndToEnd/EllieTests.cs` (Modify)

*   **Type / Scope**: test code.
*   **Proposed Changes**:
    *   Commit 1 (`test:`): add `[Quarantine("MAY-120: Ellie's startup is work in progress; ...")]`
        to `WhenStartEllie__ThenAllWheelsAreInitializedOnce` and
        `GivenNewlyStartedEllie__WhenSendAccelerateForwardMovementCommand__ThenAllWheelsSetToNonZeroForwardMotion`.
        The attribute is `TestSupport.QuarantineAttribute`, which the project
        already references.
    *   Commit 2 (`chore:`): delete the commented-out
        `WhenStartEllie__ThenArticulationJointIsInitializedOnce` (lines
        76-92). Its intent is recorded in MAY-120.

#### 2. `Ellie/EllieMainTests/README.md` and `Ellie/EllieMainTests/EndToEnd/README.md` (Modify)

*   **Type / Scope**: documentation, in commit 1.
*   **Proposed Changes**: the Invariants text "ADR 0004 records these two
    failures; they are not quarantined" becomes "they are quarantined with
    MAY-120 as the reason". Remove any mention of the commented-out test.

#### 3. `docs/adr/0004-quarantine-failing-tests-with-a-trait.md` (Modify)

*   **Type / Scope**: ADR limitations line, in commit 1.
*   **Proposed Changes**: "`EllieMainTests` has two pre-existing failures with
    no quarantine" becomes "with a quarantine (MAY-120)". A factual update,
    not a change of the decision.

### PR 2: Ellie's tests join the gate (MAY-117, High)

#### 4. `scripts/test-projects.ps1` (Modify)

*   **Type / Scope**: gate configuration.
*   **Proposed Changes**: move `Ellie/EllieMainTests/EllieMainTests.csproj`
    from `$UngatedTestProjects` to the end of `$GatedTestProjects`.
    `$UngatedTestProjects` stays, empty, with its comment changed to say what
    belongs there, so `TestProjects.Tests.ps1` keeps working.

#### 5. `Ellie/EllieMainTests/EllieMainTests.csproj` (Modify)

*   **Type / Scope**: build configuration.
*   **Proposed Changes**: import `..\..\TestSupport\TestProject.props` first,
    as the other test projects do. Remove its own references to
    `coverlet.collector`, `Microsoft.NET.Test.Sdk`,
    `xunit.runner.visualstudio` and any library the props already bring. This
    moves `Microsoft.NET.Test.Sdk` from 17.14.1 to 17.12.0 and
    `xunit.runner.visualstudio` from 3.1.4 to 3.0.1, the versions every other
    test project uses. The props turn on `TreatWarningsAsErrors` for the test
    project. Fix any warning that appears at its cause.

#### 6. `Ellie/EllieMainTests/CLAUDE.md` (Create)

*   **Type / Scope**: agent instructions.
*   **Proposed Changes**: first line `@../../TestSupport/CLAUDE.md`, as
    `TestProjects.Tests.ps1` requires of every gated project, then one line
    pointing to the README.

#### 7. `CLAUDE.md` (Modify)

*   **Type / Scope**: project rules.
*   **Proposed Changes**:
    *   "Local gate": the sentence "`Ellie\EllieMainTests` is not part of the
        gate: it can initialize physical devices" is removed. The gate runs
        Ellie's tests.
    *   "Pull requests", definition of tests: "Tests are every test the gate
        runs, plus `Ellie\EllieMainTests`" becomes "Tests are every test the
        gate runs".
    *   The table row for `GenericTests, ...` lists `Ellie\EllieMainTests`
        among the projects in `scripts\test-projects.ps1`.

#### 8. `scripts/README.md`, `README.md`, `Ellie/EllieMainTests/README.md` (Modify)

*   **Type / Scope**: documentation.
*   **Proposed Changes**: replace "not gated" and "can start physical
    devices" with "gated; mocks the driver and touches no hardware".
    `README.md` line 42 drops "EllieMainTests is not gated while Ellie is work
    in progress".

#### 9. `docs/adr/0006-run-quality-gates-locally.md` (Modify)

*   **Type / Scope**: ADR limitations line.
*   **Proposed Changes**: "`Ellie\EllieMainTests` is not gated, as before"
    becomes "is gated since MAY-117".

### PR 3: pre-push reports C# coverage (MAY-118, High)

Commits in order: the compiler ban (`feat:`), the gate seam refactoring
(`refactor:`), coverage collection and report with ADR 0018 (`feat:`), the
stability script (`feat:`).

#### 10. `Directory.Build.targets` (Create)

*   **Type / Scope**: build configuration for every project.
*   **Proposed Changes**: a `PackageReference` to
    `Microsoft.CodeAnalysis.BannedApiAnalyzers` (latest stable version at
    implementation time, exact version, `PrivateAssets=all`); an
    `AdditionalFiles` item for `$(MSBuildThisFileDirectory)BannedSymbols.txt`;
    `WarningsAsErrors` extended with `RS0030`. A comment says why the file
    exists and that loosening it is Critical. `Directory.Build.props` and
    `.editorconfig` stay unchanged because `Wiring.Tests.ps1` holds them equal
    to `quality-gates/install/`.

#### 11. `BannedSymbols.txt` (Create)

*   **Type / Scope**: analyzer input.
*   **Proposed Changes**: one line,
    `T:System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute;Hides code from the coverage ratchet (ADR 0018)`.

#### 12. `scripts/Tests/CoverageBan.Tests.ps1` (Create)

*   **Type / Scope**: Pester test, written red first.
*   **Proposed Changes**: builds a scratch class library that imports copies
    of the repository's `Directory.Build.targets` and `BannedSymbols.txt`.
    Cases:
    *   the attribute by its short name;
    *   by its full name;
    *   through a `using` alias.
    Each must fail with RS0030. A control project without the attribute must
    build. Red first: before file 10 exists, the attribute cases build.

#### 13. `scripts/gate.ps1` (Modify)

*   **Type / Scope**: gate script.
*   **Proposed Changes**:
    *   Refactoring commit: each physical-tier run writes into its own folder,
        `gate-results/run-<i>/`, with its TRX inside. `TestRunCommand`
        receives that folder and a `$Coverage` switch, false everywhere.
        Existing Gate tests pass unchanged.
    *   Feature commit: `TestRunCommand`'s default, when `$Coverage` is set,
        adds `--settings coverage.runsettings --collect "XPlat Code Coverage"`.
        The physical tier sets it for runs that are not quarantined.
    *   A new `CoverageCommand` seam receives the repository root, the
        results folder and the run list (name, project, whether physical,
        whether quarantined, folder). Its default dot-sources
        `scripts/coverage.ps1` and calls `Invoke-CoverageReport`.
    *   A new step, "Coverage report", runs after "Tests with the robot". It
        never fails the gate, unless the report itself cannot be produced
        (for example, a run's report is missing).

#### 14. `coverage.runsettings` (Create)

*   **Type / Scope**: coverlet configuration, the only one.
*   **Proposed Changes**: the `XPlat code coverage` data collector with
    `Format=json`, `SingleHit=true`, `IncludeTestAssembly=false`, and no
    `Exclude`, `ExcludeByFile` or `ExcludeByAttribute`.

#### 15. `scripts/coverage.ps1` (Create)

*   **Type / Scope**: Mayday-specific coverage measuring, dot-sourced.
*   **Proposed Changes**, as functions:
    *   `Read-CoverletReport -Path -RepoRoot`: reads one coverlet JSON file
        into records `{ Assembly; Path; Line; Covered }`. `Path` is
        repo-relative with forward slashes. Lines in files git does not track
        are dropped, such as generated `obj/*.g.cs`.
    *   `Merge-Coverage`: merges records from many runs. A line is coverable
        if any run reports it, and covered if any run hit it. The result keeps
        which runs covered each line.
    *   `Get-ProductionProjects -RepoRoot`: the `.csproj` projects in
        `Mayday.sln` whose name does not end in `Tests`, skipping solution
        folders such as `Documentation`, `Ellie` and `Mayday`, with their folder and assembly
        name.
    *   `Invoke-CoverageReport`: builds the hardware-free set (hardware-free,
        non-quarantined runs) and the merged set (plus physical runs). It
        writes `gate-results/coverage/report.txt` with every coverable line
        and its runs, and prints a summary last:
        *   covered and coverable lines per production project, for both
            sets;
        *   production projects with no report;
        *   the report path.

#### 16. `scripts/coverage-stability.ps1` (Create)

*   **Type / Scope**: exit-condition check, run by hand.
*   **Proposed Changes**: `-Runs 25 -Configuration Release`. Sets
    `MAYDAY_ROBOT_IS_CLEAR_TO_MOVE=False` and builds once. Then, per run, it
    runs every gated test project with the filter
    `Quarantine!=true&Tier!=Physical&Tier!=Manual` and coverage, into its own
    folder. It prints every line that was covered in some runs and not in
    others, and the pass count of the cadence test
    `GivenTheRealClockAnd20MsPeriod_When100PeriodsRun_ThenMeanIsWithin1PercentAnd99PercentAreWithin1Ms`.
    Exit 0 only with no flipping line and 25 green cadence runs. A
    `TestRunCommand` seam lets tests replace `dotnet test`.

#### 17. `scripts/Tests/Coverage.Tests.ps1`, `scripts/Tests/CoverageStability.Tests.ps1` and `scripts/Tests/fixtures/coverage/` (Create)

*   **Type / Scope**: Pester tests and small coverlet JSON fixtures, red first.
*   **Proposed Changes**:
    *   Normalization: absolute Windows paths become repo-relative with
        forward slashes, under any worktree root; untracked and generated
        files are dropped.
    *   Merging: union of coverable lines, covered if any run hit it; the
        same assembly from two projects merges.
    *   `Get-ProductionProjects` against the real `Mayday.sln`.
    *   The summary format.
    *   `coverage.runsettings` holds no exclusion setting and names exactly
        the json format and `SingleHit`.
    *   Stability: a flipping line is listed; a failed cadence run is counted;
        a clean series exits 0.

#### 18. `scripts/Tests/Gate.Tests.ps1` (Modify)

*   **Type / Scope**: Pester tests, new cases only.
*   **Proposed Changes**:
    *   The physical gate asks for coverage on non-quarantined runs only.
    *   It calls `CoverageCommand` with every run's folder.
    *   A coverage report step that prints problems does not fail the gate.
    *   The hardware-free gate (Stop) never collects coverage.

#### 19. `docs/adr/0018-coverage-ratchet-against-the-merge-base.md` (Create), `docs/adr/README.md`, `knowledge/INDEX.md` (Modify)

*   **Type / Scope**: decision record and indexes, in the collection commit.
*   **Proposed Changes**: ADR 0018 records the decisions of this design:
    *   the rule against the merge-base, with no stored threshold;
    *   pre-push only;
    *   hardware-free no drop and merged diff coverage;
    *   strict moves;
    *   100% of changed lines;
    *   the exemption list and its only-shrinks rule;
    *   the compiler ban;
    *   retry once, then fail closed;
    *   no SDK pin;
    *   report-only before enforcing.
    It supersedes the thresholds-file plan of the gating task summary, and
    amends ADR 0006 (what the gate runs) and ADR 0011 (what pre-push runs).
    Its status says enforcing is pending MAY-119. Both indexes list it.

#### 20. `docs/adr/0006-run-quality-gates-locally.md`, `docs/adr/0011-pre-push-gate-drives-the-robot.md` (Modify)

*   **Type / Scope**: ADR status lines.
*   **Proposed Changes**: an "Amended by ADR 0018" note, as earlier
    amendments do.

#### 21. `CLAUDE.md` (Modify)

*   **Type / Scope**: project rules.
*   **Proposed Changes**:
    *   "Local gate": the pre-push gate also measures C# coverage and reports
        it (ADR 0018).
    *   "Pull requests", Critical list, adds:
        *   loosens `coverage.runsettings`;
        *   adds an entry to `coverage-exemptions.txt`;
        *   removes or weakens the `[ExcludeFromCodeCoverage]` ban in
            `Directory.Build.targets` or `BannedSymbols.txt`;
        *   moves pre-push from enforcing back to report-only;
        *   changes the `coverlet.collector` version, because it skips no
            drop for that PR.

#### 22. `scripts/README.md`, `README.md` (Modify)

*   **Type / Scope**: documentation.
*   **Proposed Changes**: `scripts/README.md` describes `coverage.ps1`,
    `coverage-stability.ps1`, the gate's coverage step and the new seams.
    `README.md` line 42: coverage is no longer only planned; the build-wide
    ban is described next to the complexity gate.

### PR 4: the rule, report-only (MAY-119, Medium)

#### 23. `quality-gates/coverage-ratchet.ps1` (Create)

*   **Type / Scope**: portable, pure PowerShell functions, no Mayday paths.
*   **Proposed Changes**:
    *   `Get-ChangedLineMap -DiffText -UntrackedFiles`: parses
        `git diff -M -U0` output. For each branch file it returns:
        *   the set of new line numbers;
        *   the file's path at the merge-base (after renames);
        *   a function from each unchanged branch line to its base line.
        Every line of an untracked file is new. A deleted file has no branch
        lines.
    *   `Compare-Coverage -Base -BranchHardwareFree -BranchMerged
        -ChangedLines -Exemptions -ProductionProjects -ReportedAssemblies`:
        returns violations `{ Kind; Path; Line; Detail }` of the four kinds
        in the Technical Plan. Exempt files are skipped for the first three.
        It also returns exemption entries that name a missing file, as
        violations, and entries added since the merge-base, as notices.
    *   `Format-CoverageSummary -Violations -Mode -Key -BaselineSource
        -ReportPath -Limit 20`: the fixed summary lines.

#### 24. `quality-gates/Tests/CoverageRatchet.Tests.ps1` (Create)

*   **Type / Scope**: Pester tests, written red first, data in and out only.
*   **Proposed Changes**: one case each for:
    *   a new file;
    *   a deleted file;
    *   a renamed file with one edited line;
    *   moved code (counts as new);
    *   an edited line that is uncovered;
    *   an edited line that is not coverable;
    *   a dropped line;
    *   a line no longer coverable;
    *   an untracked file;
    *   an exempt file;
    *   an interface-only file (absent, assembly present: no violation);
    *   an unmeasured project;
    *   an exemption naming a missing file;
    *   an added exemption (notice only);
    *   the summary's limit of 20 entries.

#### 25. `quality-gates/README.md` (Modify)

*   **Type / Scope**: documentation.
*   **Proposed Changes**: the folder now holds two gates. Describe
    `coverage-ratchet.ps1`: its functions, its inputs as plain data, and that
    it reads no files and runs no tools.

#### 26. `coverage-exemptions.txt` (Create)

*   **Type / Scope**: committed exemption list.
*   **Proposed Changes**: the three entries from the Technical Plan, each
    with its reason and how to shrink it, in `#` comment lines above the path.

#### 27. `scripts/coverage.ps1` (Modify)

*   **Type / Scope**: Mayday-specific measuring.
*   **Proposed Changes**, new functions:
    *   `Get-CoverageMergeBase`: `git merge-base HEAD origin/master`, no
        fetch; fails with "fetch origin first" when there is none.
    *   `Get-BaselineKey`: the merge-base, `Release`, the filter,
        `dotnet --version`, a hash of `coverage.runsettings`, `scripts/coverage.ps1` and
        `quality-gates/coverage-ratchet.ps1`, and the gated project list.
    *   `Get-CoverageBaseline`: looks up
        `<git common dir>/coverage-baseline/<key hash>.json`. On a miss:
        1.  `git worktree add --detach` under `$env:TEMP`, outside the
            repository (see Measuring the merge-base);
        2.  `dotnet build Mayday.sln -c Release` there;
        3.  for each gated project that exists at the merge-base, run its
            hardware-free, non-quarantined tests
            (`Quarantine!=true&Tier!=Physical&Tier!=Manual`, the gate's
            filter; its tier part is the guard against moving the robot) with the branch's
            `coverage.runsettings`. A project with a failing
            test runs once more; if it fails again, stop measuring and
            return "baseline unavailable: <test> fails twice
            at the merge-base <commit>", which `Invoke-CoverageCheck`
            reports as a warning (see When a merge-base test fails);
        4.  normalize against the worktree root, add the merge-base's
            `Get-CoverletVersions`, write the cache entry to a temporary file
            and rename it;
        5.  remove the worktree in a `finally`.
    *   `Get-CoverletVersions -Root`: the `coverlet.collector` version
        each gated test project resolved, read from its
        `obj/project.assets.json` after the build.
    *   When any version differs between the branch and the versions stored
        in the baseline entry, `Invoke-CoverageCheck` reports the violation
        "coverlet changed: land the upgrade in a PR that changes nothing
        else" if the branch changes anything but `coverlet.collector`
        version lines in `TestSupport/TestProject.props` or a test
        `.csproj`. Otherwise it skips the no-drop and coverability checks,
        runs only the uncovered-changed-line and unmeasured-project checks,
        and prints "coverlet changed: no drop and coverability not checked".
    *   `Invoke-CoverageCheck -Mode`: gets the line map from
        `git diff -M -U0 <merge-base>` and `git ls-files --others
        --exclude-standard`, reads the exemptions at HEAD and at the
        merge-base, calls `Compare-Coverage`, writes the report, prints the
        summary. In `Report` mode it always passes. In `Enforce` mode it fails
        on any violation.

#### 28. `scripts/gate.ps1` (Modify)

*   **Type / Scope**: gate script.
*   **Proposed Changes**:
    *   a `-CoverageMode Report|Enforce` parameter, default `Report`;
    *   the coverage step calls `Invoke-CoverageCheck` instead of
        `Invoke-CoverageReport`, and its title shows the mode;
    *   with `-Physical`, the remembered pass stores the merge-base next to
        the fingerprint, so a new merge-base reruns the gate.

#### 29. `scripts/Tests/Coverage.Tests.ps1`, `scripts/Tests/Gate.Tests.ps1` (Modify)

*   **Type / Scope**: Pester tests, new cases only, scratch git repositories
    as the existing tests use.
*   **Proposed Changes**:
    *   `Coverage.Tests.ps1`, with a fake build and test seam:
        *   a cache hit reuses the entry and creates no worktree;
        *   a key part changes, so the baseline is measured again;
        *   a project fails once and then passes, so it is used;
        *   a quarantined test at the merge-base is not run, so its
            coverage is not in the baseline;
        *   a project fails twice in `Enforce` mode: the push fails, nothing
            is cached, and the worktree is removed (superseded: the push
            warns and passes unless a changed line or project fails, see When
            a merge-base test fails);
        *   a project fails twice in `Report` mode: the push passes, prints
            "baseline unavailable", skips no drop and coverability, and
            caches nothing;
        *   no merge-base gives "fetch origin first";
        *   a cache hit compares the branch's coverlet versions with the
            ones stored in the entry;
        *   a coverlet version that differs in one test project's
            `project.assets.json` fails in `Enforce` mode when the branch
            also changes a `.cs` file, and when it adds a `<Compile Remove>`
            to a test `.csproj`;
        *   the same difference in `Report` mode prints the violation and
            passes;
        *   the same difference with only the version line changed passes,
            skips no drop and coverability, and prints the notice.
    *   `Gate.Tests.ps1`:
        *   `Report` mode passes with violations;
        *   `Enforce` mode fails on them;
        *   a changed merge-base defeats the remembered pass.

#### 30. `scripts/README.md`, `docs/adr/0018-...md` (Modify)

*   **Type / Scope**: documentation.
*   **Proposed Changes**: describe the baseline, its cache and key, the
    retry, the modes and the summary. ADR 0018 adds the exemption list's
    location.

### PR 5: enforcing (MAY-119, High)

Opened only after `scripts/coverage-stability.ps1` reports 25 clean runs in
a row. The PR's Verification section quotes that output.

#### 31. `scripts/pre-push.ps1` (Modify)

*   **Type / Scope**: hook script.
*   **Proposed Changes**: passes `-CoverageMode Enforce` to `gate.ps1`.

#### 32. `scripts/Tests/PrePush.Tests.ps1` (Modify)

*   **Type / Scope**: Pester test, new case, red first.
*   **Proposed Changes**: the pre-push hook runs the gate with
    `-CoverageMode Enforce`.

#### 33. `CLAUDE.md`, `docs/adr/0018-...md`, `scripts/README.md`, `knowledge/INDEX.md` (Modify)

*   **Type / Scope**: rules and records.
*   **Proposed Changes**: "Local gate" says the pre-push gate fails on
    uncovered changed C# and on a coverage drop, how to read the summary, and
    the way through for moved code (a `test:` commit first). ADR 0018's status
    becomes "enforcing". After the PR, a task summary through the
    `record-knowledge` skill, in its own `docs:` commit.

### Verification Plan

*   **Build:** `dotnet build Mayday.sln` after PR 2 and after PR 3. PR 3's
    build must still pass with the ban in place: no file uses the attribute.
*   **Unit tests (Pester):** every new `.Tests.ps1` above, written red first,
    run by the gate's script-test step.
*   **Gate:** `scripts/gate.ps1` (Debug, through the Stop hook) on every turn.
    The pre-push gate with the robot on every code push of PRs 2 to 5.
*   **Exit condition:** `scripts/coverage-stability.ps1 -Runs 25`, without
    the robot, before PR 5.
*   **End to end, by hand, before PR 5:** on a scratch branch, add an
    untested method and run `scripts/gate.ps1 -Configuration Release
    -Physical -Force -CoverageMode Enforce` with the robot clear to move. This
    drives the robot, so the owner confirms first. Check the gate fails and the
    summary names the method's lines. Then delete a test and check the drop is
    listed. Never push the scratch branch.
*   **Not run:** physical coverage stability over many pushes is watched
    after PR 3, not gated.

--------------------------------------------------------------------------------

*Drafted with EGM*
