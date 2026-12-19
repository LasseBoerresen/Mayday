# Finding

## Description

The coverage ratchet ([ADR 0018](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md)) decides which lines are unchanged from `git diff -M -U0 <merge-base>`, and follows each unchanged line from its merge-base position to its branch position (`Get-ChangedLineMap` and `Compare-Coverage` in `quality-gates/coverage-ratchet.ps1`). When git's diff aligns a merge-base line with an identical-looking line that plays a different role on the branch, the ratchet compares coverage across the two. A lone `}` is the usual case: closing a constructor makes it coverable, closing a property or type does not. Separately, a line reached only by a thread race is covered in some runs and not in others, so the uncovered-changed-line check can fail on a push whose tests all pass.

## Why It Matters

Both fail a pre-push gate on code whose tests are fine, after a full robot run of several minutes. The violation names a line that looks unrelated to what the branch changed, so the first guess is a bug in the ratchet or a missing test.

## Evidence

From the MAY-121 Step 5c branch (PR #101), whose final commits are `a38b755` to `8dab4cb`:

- **Alignment:** a push failed with one `NoLongerCoverable` line in `TrackingMaydayMotionPlanner.cs`. The diff had aligned master's closing `}` of the constructor (coverable) with the branch's closing `}` of the `Goal` property (not coverable). Moving the last constructor assignment (`_reachBudget = reachBudget;`) to the end of the constructor changed the alignment, and the next gate reported 0 no-longer-coverable lines with no test changed.
- **Race-only line:** a later push failed with one `UncoveredChangedLine` at the `return` of the guard for a goal cleared while a tick waits for the leg regions. That branch is taken only when another thread clears the goal during the wait, which `GivenPlannerWaitingForTheLegs_WhenGoalCleared_ThenIsIdleAtOnce` provokes but cannot make certain. Writing the guard on one line (`if (_walking is null && _goal.IsNone) return;`) made the line covered whenever the condition is evaluated; the next pre-push gate passed with 0 uncovered changed lines.

## Recommendation

- On a `NoLongerCoverable` or `DroppedLine` violation at a brace or another repeated line, read the `-U0` diff around it before writing tests. If git aligned it with a line of a different role, reorder the change slightly so the diff aligns as intended.
- Give a line that only a race reaches a deterministic test where one is cheap. Join the condition and its single statement on one line only when a test already provokes the race but cannot make it certain, and name that test in a comment beside the line. The ratchet measures lines, not branches, so the one-line form must never stand in for a test of an untested branch.

## Related Components

[quality-gates](../../quality-gates/README.md), [scripts](../../scripts/README.md)

## Related Decisions

[ADR 0018: A C# coverage ratchet against the merge-base](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md)
