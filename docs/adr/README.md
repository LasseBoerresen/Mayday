# Architectural decision records

ADRs record significant decisions, the alternatives considered, and consequences. Use [the ADR template](../../templates/adr-template.md), assign the next `NNNN-short-title.md` filename, and distinguish accepted policy from proposals. Do not rewrite history: a changed decision needs a new ADR linking its predecessor; mark the old record Superseded and update the [knowledge index](../../knowledge/INDEX.md).

For decisions about dependencies, API relationships, or interactions, add or link a small editable diagram when it makes the tradeoffs clearer. Explicitly label proposed changes versus existing code; [diagram conventions](../architecture/README.md#diagram-conventions) apply.

## Decisions

| ADR | Status | Scope |
|---|---|---|
| [0001 - Stable robot abstractions](0001-stable-robot-abstractions.md) | Accepted; enforcement inside Mayday amended and limitation superseded by 0016 | Dependency direction across the two robots |
| [0002 - Hardware access at the adapter boundary](0002-hardware-adapter-boundary.md) | Accepted | Device communication and test substitution |
| [0003 - Gate pull requests with one aggregate check](0003-gate-pull-requests-with-one-aggregate-check.md) | Superseded by 0006 | Merge gating and the master ruleset |
| [0004 - Quarantine failing tests with a trait](0004-quarantine-failing-tests-with-a-trait.md) | Accepted | Handling known-failing tests |
| [0005 - Test tiers for physical and simulated runs](0005-test-tiers-for-physical-and-simulated-runs.md) | Accepted, partly implemented; pre-push gating superseded by 0011 | Physical versus simulated test selection |
| [0006 - Run quality gates locally](0006-run-quality-gates-locally.md) | Accepted; pre-push hook superseded by 0011; amended by 0018 and 0024 | Local gate and hooks; GitHub CI optional |
| [0007 - Infrastructure code is tested like product code](0007-infrastructure-code-is-tested-like-product-code.md) | Accepted | Tests for scripts, hooks and CI config |
| [0008 - Cyclomatic complexity gate with CA1502](0008-cyclomatic-complexity-gate-with-ca1502.md) | Accepted; amended by 0028 | Complexity limit of 12 in the build, hooks, portable folder |
| [0009 - Manual robot tests confirmed by a human](0009-manual-robot-tests-confirmed-by-a-human.md) | Accepted; amended 2026-12-29: comment after the yes or no | Physical tests asserted by the person watching |
| [0010 - Local Claude review of every pull request](0010-local-claude-review-of-every-pull-request.md) | Accepted; review start amended by 0014; description checks added by 0015; vision checks added by 0017 | Independent, comment-only review by a local headless session; not a gate |
| [0011 - The pre-push gate drives the robot](0011-pre-push-gate-drives-the-robot.md) | Accepted; amended by 0018 and 0023 | Physical tier, skips and quarantine on every code push |
| [0012 - The PR reviewer reads Linear](0012-pr-reviewer-reads-linear.md) | Accepted; tool list amended by 0027 | Read-only Linear tools for titled issue links; amends 0010's tool boundary |
| [0013 - Right legs reverse the coxa and look up the left-leg map mirrored in Y](0013-right-legs-reverse-coxa-and-mirrored-posture-lookup.md) | Accepted | Right coxa direction in model and servos; mirrored posture lookup |
| [0014 - The authoring session follows the PR review](0014-authoring-session-follows-the-review.md) | Accepted; amended by 0015 | Session starts the review after its push, fixes Major findings, stops when none are left or after 3 reviews; amends 0010 |
| [0015 - PR descriptions set a risk level and list test changes](0015-pr-descriptions-set-a-risk-level.md) | Accepted; top block and risk criteria amended by 0017; design diagrams added by 0026 | Risk level and test changes in PR descriptions, checked by the reviewer; amends 0010 and 0014 |
| [0016 - Projects are deployment units, and Mayday's namespace directions are checked by the build](0016-projects-are-deployment-units-and-namespaces-are-checked.md) | Accepted | One Mayday project; NsDepCop fails the build on the directions Mayday's former projects forbade; amends 0001 |
| [0017 - Issues and pull requests name the vision outcome they serve](0017-work-names-the-vision-outcome-it-serves.md) | Accepted | `**Vision:**` line in issues and PR top blocks, vision fit checked before planning, vision risk criteria; amends 0015 |
| [0018 - A C# coverage ratchet against the merge-base](0018-coverage-ratchet-against-the-merge-base.md) | Accepted; enforcing in pre-push since MAY-119 | Pre-push coverage: changed lines covered, covered lines stay covered, no stored threshold; `[ExcludeFromCodeCoverage]` banned in the build; amends 0006 and 0011 |
| [0019 - Behaviors stop gracefully before the robot's loops are cancelled](0019-behaviors-stop-gracefully.md) | Accepted | `BehaviorController.StopAsync` with a deadline; `MaydayRobot.StopAsync` orders graceful then hard; Ctrl+C stops within 2 s, a second Ctrl+C at once |
| [0020 - Fusion 360 is the CAD source; the repository holds exports](0020-fusion-is-the-cad-source-the-repository-holds-exports.md) | Accepted | Mechanical design in Fusion; BOM, wiring, power budget and exports in `hardware/` |
| [0021 - The C# structure stays the kinematic source](0021-the-csharp-structure-stays-the-kinematic-source.md) | Accepted | Kinematics in C#; simple collision shapes; description file once a simulator is chosen |
| [0022 - Mayday walks by reactive stepping](0022-mayday-walks-by-reactive-stepping.md) | Accepted | The planner owns the feet; a pure walking core lifts legs by rules, not a script; hard and soft regions; ground frame; 0.5 s goal timeout; seeding and out-of-reach feet amended by 0025 |
| [0023 - Sessions share the robot through a lock](0023-sessions-share-the-robot-through-a-lock.md) | Accepted | `robot.lock` in the git common dir, held by the physical gate around the connected check and the physical runs only; waiters name the holder; `robot-status.ps1`; amends 0011 |
| [0024 - The turn-end gate skips script tests that a change cannot affect](0024-turn-end-gate-skips-unaffected-script-tests.md) | Accepted | A C#-only or documentation change runs only the two script test files that read those; pre-push runs all; amends 0006 |
| [0025 - Sitting and standing are body heights of the walking planner](0025-sitting-and-standing-are-body-heights.md) | Accepted | Sit and stand by goal, no procedure; feet outside reach step in; the stance widens for a low body; reach budget down to 0.03 m; amends 0022 |
| [0026 - PR descriptions show a changed design in before and after diagrams](0026-pr-descriptions-show-a-changed-design-in-diagrams.md) | Accepted | Class and sequence diagrams in PR descriptions when types, dependencies or calls change, checked by the reviewer; amends 0015 |
| [0027 - The PR reviewer reads Linear through two generic tools](0027-pr-reviewer-reads-linear-through-two-generic-tools.md) | Accepted | `RetrieveEntities` and `SearchEntities` replace the four renamed Linear tools; amends 0012 |
| [0028 - Cognitive complexity limit with Sonar's S3776](0028-cognitive-complexity-limit-with-sonar-s3776.md) | Accepted | Cognitive complexity limit of 10 in the build, from a pinned LGPL version of the Sonar package; amends 0008 |
