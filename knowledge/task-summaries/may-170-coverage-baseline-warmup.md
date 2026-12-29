# Warm the coverage baseline before the push (MAY-170)

## Problem

The pre-push coverage ratchet ([ADR 0018](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md)) caches the merge-base's hardware-free coverage in `<git common dir>/coverage-baseline`. The first push after `origin/master` moved missed the cache and measured the merge-base while the push waited: about 25 s of build and 2.5 min of tests, about 5 min on a loaded machine.

## Solution

- `scripts/coverage-warmup.ps1` runs as a second Claude Code `Stop` hook. It computes the key a push would for `origin/master` and, on a miss, starts itself detached to measure that baseline with `Get-CoverageBaseline`, holding `<key>.lock` (a file open with no sharing) for the whole measurement.
- It starts only while the robot's adapter is present.
- A push that misses the cache while a warm-up holds the key's lock waits for it (`Wait-CoverageBaselineLock`, polled once a second, at most 15 minutes), then reads the entry. It measures itself when the wait times out or the warm-up cached nothing. A lock file no process holds is not waited for.
- After any entry is written, `Remove-StaleCoverageBaselines` keeps the 5 newest entries by last write time and deletes the rest with their lock, log and results folder, skipping an entry whose lock is held.

See [scripts/README.md](../../scripts/README.md) for the full behavior.

## Decisions Made

- **Trigger:** a `Stop` hook, since `git fetch` runs no hook and `Stop` fires every turn. A separate hook entry keeps `claude-stop-gate.ps1` and `gate.ps1` unchanged.
- **No line covered only without the robot:** a trial baseline measured with Mayday unplugged made an unrelated push fail for four "dropped" lines: three skip reasons of physical tests, covered only when the robot is not clear to move, and the error of an adapter that does not open. The attributes now set the reason in one statement and `FtdiStatus.Check` has unit tests of its own, so the lines are covered either way. A first version instead threw a measurement away when the robot's state changed or another session used it; but every push uses the robot before its coverage check, so a push that waited for a warm-up always got nothing.
- **Adapter present:** without it the lines after the open are not covered, which could hide a drop but not fail a push. A push cannot run without the robot, so the warm-up does not either.
- **Lock:** an unshared open file. A crashed holder releases it with its process, so no lock goes stale.
- **Wait, not a second measurement (owner-accepted):** the push reuses the warm-up's lock instead of coordination of its own. 15 minutes is three times the slowest warm-up seen.
- **Keep 5 entries (owner-accepted):** a push reads the baseline of `origin/master` or of a commit close behind it; 5 covers that, the Debug and Release keys and a few branches not yet rebased.
- **No warm-up for branches behind `origin/master` (owner-accepted):** rebasing onto `origin/master` before a push is the norm, so those merge-bases are rare; a push from one measures its baseline as before.
- **Normal priority:** below normal, the real-clock cadence test failed at the merge-base under load.

## Tradeoffs

- Each `Stop` costs about 1 s more for the key, about 2 s on a miss.
- No warm-up starts while the robot is off.
- A miss runs a hidden build and every hardware-free test in a temporary worktree, which competes with the session's own gate for the machine.
- The push does not take the lock while it measures, so a warm-up may still measure the same key beside it; that costs background time only.
- An evicted entry costs one re-measurement.

## Follow-up Work

None recorded.

## Related ADRs

[ADR 0018](../../docs/adr/0018-coverage-ratchet-against-the-merge-base.md), [ADR 0006](../../docs/adr/0006-run-quality-gates-locally.md), [ADR 0007](../../docs/adr/0007-infrastructure-code-is-tested-like-product-code.md)

## Related Findings

[Claude Code background tasks and hooks](../findings/claude-code-background-tasks-and-hooks.md), [Worktrees share the main checkout's hooks](../findings/absolute-hooks-path-shared-by-worktrees.md), [$PSScriptRoot is empty in a script's parameter defaults under Windows PowerShell](../findings/psscriptroot-empty-in-param-defaults.md)

## Related Root Causes

None recorded.

## Related Lessons Learned

None recorded. Compare the failed attempt [Wait machinery around a detached PR reviewer](../failed-attempts/review-wait-machinery.md): there the waiter had to infer when detached work was done; here the process doing the work holds the lock, so its release is the signal.
