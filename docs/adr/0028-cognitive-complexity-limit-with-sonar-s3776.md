# Cognitive complexity limit with Sonar's S3776

## Status

Accepted. Amends [ADR 0008](0008-cyclomatic-complexity-gate-with-ca1502.md): the complexity gate also limits cognitive complexity, and uses a second analyzer package.

## Context

CA1502 counts branches and ignores nesting: three `if`s in a row score the same as three `if`s inside each other. Cognitive complexity adds more for each level of nesting, which is closer to how hard a method is to follow. [MAY-115: Need: Cognitive Complexity of code should remain below a certain threshold](https://linear.app/mayday-robot/issue/MAY-115) asks for a limit on it, and the owner chose 10.

Measured on 2026-12-30, 38 members scored 4 or more. Three were over 10 (17, 15 and 12) and the next highest scored 9. The sit and stand work that landed the same day brought two more over it (12 and 11).

## Decision

- Sonar's rule S3776 is a build error above 10, for methods and property accessors, next to CA1502 at 12. The limit is in `SonarLint.xml`, the severity in `.editorconfig`.
- The rule comes from `SonarAnalyzer.CSharp`, pinned to 9.32.0.97167. `SonarRules.globalconfig` turns every rule of that version off by ID, and `.editorconfig` turns S3776 on.
- The files are part of `quality-gates/install`, so the portable folder brings both limits.
- The members over the limit were simplified first, so there is no baseline and no suppression.

## Alternatives Considered

- The current `SonarAnalyzer.CSharp` (10.x): its Sonar Source-Available License covers only a "Non-competitive Purpose", which excludes using AI technology that is not part of the program to work with the data it provides. The Claude Code hook feeds the analyzer's errors to Claude. 9.32 is the last version under the LGPL and gave the same scores on this code.
- Our own analyzer or script: no package, but a rule to write, test and keep up with C#.
- Sonar's default limit of 15: only one test helper would have changed.
- Turning the other rules off by category in `.editorconfig`: tried, and the rules still fired.
- Naming the file `.globalconfig`, which needs no line in `Directory.Build.props`: the compiler collects such files from every parent folder, and a key set in two of them is unset. Git worktrees under `.claude/worktrees` would then lose the settings.

## Why

It runs in the build like CA1502, so the IDE, the hook and both gates enforce it without a new step.

## Consequences

- Benefits: nested code is rejected where it is written. For a method made of plain `if`s and loops this limit is the stricter one; for a flat `switch`, CA1502 is.
- Costs: a package pinned to an old version. Full rebuilds showed no slowdown above the noise (7.7 to 11.8 s with a Sonar package, 8.0 to 13.4 s without).
- Limitations: 9.32 gets no fixes, so C# syntax added later may be miscounted or missed. The baseline mode of `complexity-gate.ps1` covers CA1502 only. PowerShell has no limit yet ([MAY-181: Need: PowerShell code over the complexity limit fails the gate](https://linear.app/mayday-robot/issue/MAY-181)).

## Related Components

[quality-gates](../../quality-gates/README.md)

## Related ADRs

[0006](0006-run-quality-gates-locally.md), [0007](0007-infrastructure-code-is-tested-like-product-code.md), [0008](0008-cyclomatic-complexity-gate-with-ca1502.md)

## Related Findings

None recorded.

## Related Root Causes

None recorded.
