# The turn-end gate skips script tests that a change cannot affect

## Status

Accepted. Amends [ADR 0006](0006-run-quality-gates-locally.md): the turn-end gate no longer runs every script test on every change.

## Context

The turn-end gate runs at the end of every turn that changed code. On 2026-12-29 the Pester tests of the scripts took 60 to 70 s of it on the development PC, more than all C# tests together once those were made faster ([MAY-163: Need: Automated tests are faster](https://linear.app/mayday-robot/issue/MAY-163)). They are limited by the processor, so more workers do not help.

Most turns change only C#. The script tests check scripts, hooks, settings and project files, mostly in scratch repositories. A search of them for the repository files they read found two that read what a C# or documentation change touches: `quality-gates/Tests/Wiring.Tests.ps1` scans every `.cs` file for unjustified CA1502 suppressions, and `scripts/Tests/TestProjects.Tests.ps1` reads the test projects' `CLAUDE.md`.

## Decision

- After all script tests pass, the gate remembers a fingerprint of the files they depend on, per worktree and for every configuration: the files of the whole-tree fingerprint, except `.cs` files outside `scripts/` and `quality-gates/`.
- While that fingerprint is unchanged, the turn-end gate runs only the two files above. Any other change, in a script, a project file, a setting or a file type nobody thought of, runs them all.
- The pre-push gate (`-Physical`) and `-Force` always run them all.
- A new script test that reads the repository's C# or documentation is added to `$ScriptTestsReadingSources` in `scripts/gate.ps1`.

## Alternatives Considered

- Make the script tests faster only ([MAY-172: Need: the gate's Pester tests run in under 20 s and still test the same behavior](https://linear.app/mayday-robot/issue/MAY-172)): still wanted, but every C# turn would keep paying for tests it cannot break.
- List the files the script tests depend on instead of those they do not: a forgotten file would be skipped silently; this way a forgotten one only costs time.
- Skip in the pre-push gate too: nothing would then run every test before a pull request.

## Why

The gate already skips everything for an unchanged tree. This applies the same rule to the part of the gate whose inputs did not change.

## Consequences

- Benefits: a turn that changes only C# ends about a minute sooner.
- Costs: a script test broken by something outside the repository, such as an update of the .NET SDK, git, Pester or Windows, or one that fails now and then, is noticed later: at the next script change or push.
- Limitations: a script test that starts to read C# or documentation without being listed is skipped wrongly until the push. Nothing checks the list for completeness.

## Related Components

[scripts](../../scripts/README.md), [quality-gates](../../quality-gates/README.md)

## Related ADRs

[0006](0006-run-quality-gates-locally.md), [0007](0007-infrastructure-code-is-tested-like-product-code.md), [0011](0011-pre-push-gate-drives-the-robot.md)

## Related Findings

[The slowest 5% of tests take 95% of the test time](../../knowledge/findings/slowest-tests-take-most-test-time.md)

## Related Root Causes

None recorded.
