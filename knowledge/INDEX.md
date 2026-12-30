# Repository Knowledge Index

Start here before significant work. Read [CLAUDE.md](../CLAUDE.md), the affected [component READMEs](#component-directory), and the underlying records; this index is a map, not a substitute for evidence. Search all record directories for related concepts. Whenever significant knowledge is added or an ADR changes status, update this index and the corresponding directory README in the same change. Keep links and "recent" lists current; do not invent history to populate a section.

## Most Important Architectural Decisions

- [ADR 0001: Stable robot abstractions](../docs/adr/0001-stable-robot-abstractions.md)
- [ADR 0002: Hardware access at the adapter boundary](../docs/adr/0002-hardware-adapter-boundary.md)
- [ADR 0003: Gate pull requests with one aggregate check](../docs/adr/0003-gate-pull-requests-with-one-aggregate-check.md) (Superseded by ADR 0006)
- [ADR 0004: Quarantine failing tests with a trait](../docs/adr/0004-quarantine-failing-tests-with-a-trait.md)
- [ADR 0005: Test tiers for physical and simulated runs](../docs/adr/0005-test-tiers-for-physical-and-simulated-runs.md) (Accepted; `Tier` trait in use, simulated tier not built; pre-push gating superseded by ADR 0011)
- [ADR 0006: Run quality gates locally](../docs/adr/0006-run-quality-gates-locally.md)
- [ADR 0007: Infrastructure code is tested like product code](../docs/adr/0007-infrastructure-code-is-tested-like-product-code.md)
- [ADR 0008: Cyclomatic complexity gate with CA1502](../docs/adr/0008-cyclomatic-complexity-gate-with-ca1502.md)
- [ADR 0009: Manual robot tests confirmed by a human](../docs/adr/0009-manual-robot-tests-confirmed-by-a-human.md) (amended 2026-12-29: comment after the yes or no)
- [ADR 0010: Local Claude review of every pull request](../docs/adr/0010-local-claude-review-of-every-pull-request.md)
- [ADR 0011: The pre-push gate drives the robot](../docs/adr/0011-pre-push-gate-drives-the-robot.md) (supersedes the pre-push parts of ADR 0005 and 0006)
- [ADR 0012: The PR reviewer reads Linear](../docs/adr/0012-pr-reviewer-reads-linear.md) (amends ADR 0010's tool boundary)
- [ADR 0013: Right legs reverse the coxa and look up the left-leg map mirrored in Y](../docs/adr/0013-right-legs-reverse-coxa-and-mirrored-posture-lookup.md)
- [ADR 0014: The authoring session follows the PR review](../docs/adr/0014-authoring-session-follows-the-review.md) (amends ADR 0010's review start)
- [ADR 0015: PR descriptions set a risk level and list test changes](../docs/adr/0015-pr-descriptions-set-a-risk-level.md) (amends ADR 0010's reviewer prompt and ADR 0014's review loop)
- [ADR 0016: Projects are deployment units, and Mayday's namespace directions are checked by the build](../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md) (amends ADR 0001's enforcement inside Mayday)
- [ADR 0017: Issues and pull requests name the vision outcome they serve](../docs/adr/0017-work-names-the-vision-outcome-it-serves.md) (amends ADR 0010's reviewer prompt, and ADR 0015's top block and risk criteria)
- [ADR 0018: A C# coverage ratchet against the merge-base](../docs/adr/0018-coverage-ratchet-against-the-merge-base.md) (enforcing in pre-push since MAY-119; amends ADR 0006 and 0011; supersedes the thresholds file in the gating task summary)
- [ADR 0019: Behaviors stop gracefully before the robot's loops are cancelled](../docs/adr/0019-behaviors-stop-gracefully.md)
- [ADR 0020: Fusion 360 is the CAD source; the repository holds exports](../docs/adr/0020-fusion-is-the-cad-source-the-repository-holds-exports.md)
- [ADR 0021: The C# structure stays the kinematic source](../docs/adr/0021-the-csharp-structure-stays-the-kinematic-source.md)
- [ADR 0022: Mayday walks by reactive stepping](../docs/adr/0022-mayday-walks-by-reactive-stepping.md)
- [ADR 0023: Sessions share the robot through a lock](../docs/adr/0023-sessions-share-the-robot-through-a-lock.md) (amends ADR 0011)
- [ADR 0024: The turn-end gate skips script tests that a change cannot affect](../docs/adr/0024-turn-end-gate-skips-unaffected-script-tests.md) (amends ADR 0006)
- [ADR 0025: Sitting and standing are body heights of the walking planner](../docs/adr/0025-sitting-and-standing-are-body-heights.md) (amends ADR 0022)
- [ADR 0026: PR descriptions show a changed design in before and after diagrams](../docs/adr/0026-pr-descriptions-show-a-changed-design-in-diagrams.md) (amends ADR 0015)
- [ADR 0027: The PR reviewer reads Linear through two generic tools](../docs/adr/0027-pr-reviewer-reads-linear-through-two-generic-tools.md) (amends ADR 0012)
- [ADR 0028: Cognitive complexity limit with Sonar's S3776](../docs/adr/0028-cognitive-complexity-limit-with-sonar-s3776.md) (amends ADR 0008)

## Architectural Constraints

- Dependencies should point toward stable shared contracts, not from `RobotDomain` into robot-specific projects ([architecture map](../docs/architecture/README.md)). `MaydayDomain`'s former reference to `Dynamixel` was a [documented exception](findings/mayday-domain-hardware-reference.md), resolved by the merge into `Mayday/Mayday`. Inside `Mayday/Mayday`, the build fails on a namespace dependency its former projects forbade ([ADR 0016](../docs/adr/0016-projects-are-deployment-units-and-namespaces-are-checked.md)).
- Physical tests and startup can move real hardware: [physical-run pitfall](pitfalls/physical-runs.md).
- Port access must remain serialized and scheduler changes require timing/safety review ([Dynamixel](../Dynamixel/README.md), [RobotDomain/Time](../RobotDomain/Time/README.md)).
- Methods may not exceed cyclomatic complexity 12 (CA1502) or cognitive complexity 10 (S3776): the build fails, with early feedback from a Claude Code hook ([ADR 0008](../docs/adr/0008-cyclomatic-complexity-gate-with-ca1502.md), [ADR 0028](../docs/adr/0028-cognitive-complexity-limit-with-sonar-s3776.md), [quality-gates](../quality-gates/README.md)).
- The quality gate runs locally (`scripts\gate.ps1`, enforced by a Claude Code Stop hook and a pre-push hook); GitHub CI is optional ([ADR 0006](../docs/adr/0006-run-quality-gates-locally.md)). A separate, local Claude Code session reviews every pull request, advisory only ([ADR 0010](../docs/adr/0010-local-claude-review-of-every-pull-request.md)); the authoring session starts it after each push and fixes its Major findings before asking the owner ([ADR 0014](../docs/adr/0014-authoring-session-follows-the-review.md)). PR descriptions state a risk level that sets how deep the owner reads, and list every test change ([ADR 0015](../docs/adr/0015-pr-descriptions-set-a-risk-level.md)), and show a changed design in before and after diagrams ([ADR 0026](../docs/adr/0026-pr-descriptions-show-a-changed-design-in-diagrams.md)). Scripts and other infrastructure code are tested too ([ADR 0007](../docs/adr/0007-infrastructure-code-is-tested-like-product-code.md)). A test known to fail is quarantined with a recorded reason, not skipped ([ADR 0004](../docs/adr/0004-quarantine-failing-tests-with-a-trait.md)). A code push runs the physical tier on the robot and fails on any skipped test and on a quarantined test that passes ([ADR 0011](../docs/adr/0011-pre-push-gate-drives-the-robot.md)). It also measures C# coverage and fails on uncovered changed lines and drops against the merge-base; `[ExcludeFromCodeCoverage]` fails the build ([ADR 0018](../docs/adr/0018-coverage-ratchet-against-the-merge-base.md)).

## Known Pitfalls

- [Physical runs are not ordinary tests](pitfalls/physical-runs.md)
- [Using measured angle as every interpolation baseline](pitfalls/interpolation-baseline.md)
- [Periodic loops in tests](pitfalls/periodic-loops-in-tests.md)
- [Q's `-` operator returns inverse(a)·b](pitfalls/q-minus-operator-direction.md)
- [Git location variables inherited from hooks](pitfalls/git-env-inherited-from-hooks.md)
- [Posture lookups that silently keep the current posture](pitfalls/posture-map-silent-fallback.md)
- [Native stderr under the Stop preference](pitfalls/native-stderr-under-stop-preference.md)
- [Tests that look for leftovers in the shared temp folder](pitfalls/leftovers-in-the-shared-temp-folder.md)
- [Stale saved leg regions after a code change without a `BuildVersion` bump](pitfalls/stale-saved-leg-regions.md)

## Recent Failed Attempts

- [A braking forecast for reactive stepping (MAY-121)](failed-attempts/braking-forecast-for-reactive-stepping.md)
- [Sway as a random walk within half the reach budget (MAY-111)](failed-attempts/sway-random-walk-within-half-budget.md)
- [Wait machinery around a detached PR reviewer (PR #57)](failed-attempts/review-wait-machinery.md)
- [Measured-angle interpolation baseline](failed-attempts/measured-angle-interpolation.md)

## Common Root Causes

- [Interpolation drift from a measured-angle baseline](root-causes/interpolation-baseline-drift.md)
- [Test host crash from scheduler FailFast](root-causes/test-host-crash-from-scheduler-failfast.md)
- [Step angle conversion used 4,094 counts per revolution](root-causes/step-angle-4094-counts.md)
- [Empty leg posture map rejected by its own callers](root-causes/empty-leg-posture-map.md)
- [Tests that passed locally failed on a clean CI runner](root-causes/tests-failing-only-on-a-clean-runner.md)
- [Q.Rotate rejected positions longer than 1.1 m](root-causes/q-rotate-wrapped-position-in-q.md)
- [Transform.HalfWayTo returned the wrong transform](root-causes/transform-halfway-to-wrong-result.md)
- [Pushing from a linked worktree turned the shared repository bare](root-causes/inherited-git-dir-in-worktree-hooks.md)
- [The rear femur motor hit the body](root-causes/rear-femur-hits-body.md)
- [User secrets override environment variables in tests](root-causes/user-secrets-override-environment.md)
- [Physical tests leak the robot's serial adapter](root-causes/physical-tests-leak-the-serial-adapter.md)
- [The tip position test used the one-posture neutral map](root-causes/tip-position-test-used-neutral-map.md)
- [Parallel tests stalled the real-clock cadence test](root-causes/real-clock-test-stalled-by-parallel-tests.md)
- [A late status packet was read as a joint's goal position](root-causes/late-status-packet-read-as-goal-position.md)
- [Parallel tests each built the leg regions](root-causes/concurrent-leg-regions-builds.md)

## Frequently Used Findings

- [The slowest 5% of tests take 95% of the test time](findings/slowest-tests-take-most-test-time.md)
- [StandingWide puts the tips outside the hard regions](findings/standing-wide-outside-hard-regions.md)
- [Building the leg regions takes about 2 s; loading saved ones about 0.3 s](findings/leg-regions-build-time.md)
- [The coverage ratchet pairs lines by diff alignment](findings/coverage-ratchet-pairs-lines-by-diff-alignment.md)
- [Each leg has room to step about 9 cm in every direction on the default map](findings/leg-step-room.md)
- [Lean reach budget: 0.025 rev and 0.016 m, set by the posture map](findings/lean-reach-budget.md)
- [MaydayDomain referenced Dynamixel (resolved)](findings/mayday-domain-hardware-reference.md)
- [PeriodicScheduler is constructed inside four production classes](findings/scheduler-constructed-inside-domain-classes.md)
- [PeriodicScheduler.Wait ignores cancellation](findings/periodic-scheduler-wait-ignores-cancellation.md)
- [PeriodicScheduler cannot be stepped under a fake clock](findings/periodic-scheduler-not-steppable-under-fake-time.md)
- [Posture map lookups are accurate to about 4 mm near the feet, 1 cm farther out](findings/posture-map-accuracy.md)
- [The model and the robot disagreed on the right coxa direction (resolved, ADR 0013)](findings/right-coxa-direction-mismatch.md)
- [Worktrees share the main checkout's hooks](findings/absolute-hooks-path-shared-by-worktrees.md)
- [Claude Code background tasks and hooks](findings/claude-code-background-tasks-and-hooks.md)
- [$PSScriptRoot is empty in a script's parameter defaults under Windows PowerShell](findings/psscriptroot-empty-in-param-defaults.md)
- [Onboard charger and BMS candidates](findings/onboard-charger-and-bms-candidates.md)
- [The Dynamixel SDK takes any status packet from a servo as the answer to a single read](findings/dynamixel-sdk-single-read-accepts-any-status-packet.md)
- [`exit` in a script called with `&` ends only that script](findings/exit-in-a-script-called-with-ampersand.md)

## Recent Lessons Learned

- [In the script tests, setup cost more than the behavior under test](lessons-learned/setup-cost-more-than-the-behavior-under-test.md)
- [Decode a garbage value's bytes before guessing its source](lessons-learned/decode-a-garbage-value-before-guessing-its-source.md)
- [A plan re-made from the current state every tick never arrives](lessons-learned/replan-each-tick-never-arrives.md)
- [A ratchet that reads C# by pattern has a long tail of bypasses](lessons-learned/ratchet-by-pattern-reading-has-a-long-tail.md)
- [Predict on the echo model before a physical run](lessons-learned/predict-on-echo-before-hardware.md)
- [Infrastructure tests must pass inside the thing they test](lessons-learned/infrastructure-tests-run-in-a-different-environment.md)
- [Separate trajectory goals from measured joint state](lessons-learned/goal-versus-measured-state.md)
- [Make tests able to fail on the bug they guard](lessons-learned/tests-must-discriminate.md)

## Recently Completed Tasks

- [Warm the coverage baseline before the push (MAY-170)](task-summaries/may-170-coverage-baseline-warmup.md)
- [The tracking planner steps (MAY-121 Step 5c)](task-summaries/may-121-step5c-tracking-planner.md)
- [Design how Mayday walks at the commanded twist (MAY-121)](task-summaries/may-121-reactive-stepping-design.md)
- [C# coverage ratchet against the merge-base (MAY-60)](task-summaries/may-60-coverage-ratchet.md)
- [Mayday tilts its thorax within a reach budget (MAY-111)](task-summaries/may-111-thorax-tilt.md)
- [Mayday has Ellie's project structure, with namespace rules checked (MAY-59)](task-summaries/may-59-project-structure.md)
- [Quarantine cleanup and right-leg mirroring (MAY-75, MAY-77, MAY-78, MAY-79)](task-summaries/quarantine-cleanup-and-right-leg-mirroring.md)
- [Physical pre-push gate (MAY-80)](task-summaries/physical-pre-push-gate.md)
- [Lean test and manual robot tests](task-summaries/lean-test-and-manual-robot-tests.md)
- [Gate pull requests and establish a test baseline](task-summaries/pr-gating-and-test-baseline.md)
- [Migrate agent guidance to CLAUDE.md](task-summaries/claude-md-migration.md)
- [Repository memory foundation](task-summaries/repository-memory-foundation.md)

## Component Directory

| Area | Documentation |
|---|---|
| Shared | [Generic](../Generic/README.md) ([Terminals](../Generic/Terminals/README.md)), [RobotDomain](../RobotDomain/README.md) ([Behavior](../RobotDomain/Behavior/README.md), [Geometry](../RobotDomain/Geometry/README.md), [System.Numerics](../RobotDomain/Geometry/SystemNumerics/README.md), [Motion](../RobotDomain/Motion/README.md), [Physics](../RobotDomain/Physics/README.md), [Structures](../RobotDomain/Structures/README.md), [Time](../RobotDomain/Time/README.md)) |
| Mayday | [Mayday](../Mayday/README.md): [Mayday/Mayday](../Mayday/Mayday/README.md) ([Domain](../Mayday/Mayday/Domain/README.md) ([Components](../Mayday/Mayday/Domain/Components/README.md), [MotionPlanning](../Mayday/Mayday/Domain/MotionPlanning/README.md) ([Internal/Gait](../Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md))), [Behaviors](../Mayday/Mayday/Behaviors/README.md), [DataAccess](../Mayday/Mayday/DataAccess/README.md) ([Geometry](../Mayday/Mayday/DataAccess/Geometry/README.md)), [Robots](../Mayday/Mayday/Robots/README.md)) |
| Hardware | [Dynamixel](../Dynamixel/README.md), [Mayday hardware](../hardware/mayday/README.md) |
| Ellie | [Ellie](../Ellie/README.md): [EllieMain](../Ellie/EllieMain/README.md) ([Base](../Ellie/EllieMain/Base/README.md), [Behaviors](../Ellie/EllieMain/Behaviors/README.md), [MotionPlanning](../Ellie/EllieMain/MotionPlanning/README.md), [Structures](../Ellie/EllieMain/Structures/README.md)), [EllieMainTests](../Ellie/EllieMainTests/README.md) |
| Tests and other projects | [scripts](../scripts/README.md), [quality-gates](../quality-gates/README.md), [GenericTests](../GenericTests/README.md), [RobotDomainTests](../RobotDomainTests/README.md), [DynamixelTests](../DynamixelTests/README.md), [MaydayTests](../Mayday/MaydayTests/README.md), [TestSupport](../TestSupport/README.md), [TestSupportTests](../TestSupportTests/README.md) |

## Documentation Structure

- [Vision](../VISION.md) ([Mayday](../Mayday/VISION.md), [Ellie](../Ellie/VISION.md)): ranked purposes, long-term outcomes and current gaps that every change works toward.
- [Root overview](../README.md) and [architecture map](../docs/architecture/README.md): intent and dependencies.
- [ADRs](../docs/adr/README.md): decisions and supersession history.
- [Designs](../docs/designs/README.md): designs for planned changes, such as the [PR review loop (MAY-84)](../docs/designs/may-84-review-loop.md).
- [Knowledge categories](#where-to-record-new-knowledge): evidence, mistakes, and work history.
- [Templates](../templates/README.md): required record format.
- [Diagram conventions and architecture example](../docs/architecture/README.md#diagram-conventions): how to document relationships and interactions visually without obscuring current implementation.

## Where To Record New Knowledge

| New knowledge | Location |
|---|---|
| Decision, alternatives, deviation | [ADRs](../docs/adr/README.md) |
| Design for a planned change | [Designs](../docs/designs/README.md) |
| Discovery supported by evidence | [Findings](findings/README.md) |
| Diagnosed failure and prevention | [Root causes](root-causes/README.md) |
| Transferable insight | [Lessons learned](lessons-learned/README.md) |
| Recurring hazard | [Pitfalls](pitfalls/README.md) |
| Abandoned approach and why | [Failed attempts](failed-attempts/README.md) |
| Significant completed work | [Task summaries](task-summaries/README.md) |
| Changed responsibility or API | Affected component README |
