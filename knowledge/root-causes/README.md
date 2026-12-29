# Root causes

Record diagnosed incidents with symptoms, investigation evidence, the mechanism, resolution, and prevention using [the root cause template](../../templates/root-cause-template.md). Distinguish contemporaneous notes from verified current behavior. Link related work and update the [index](../INDEX.md) when an entry is significant.

## Entries

- [Interpolation drift from a measured-angle baseline](interpolation-baseline-drift.md)
- [Test host crash from scheduler FailFast](test-host-crash-from-scheduler-failfast.md)
- [Step angle conversion used 4,094 counts per revolution](step-angle-4094-counts.md)
- [Empty leg posture map rejected by its own callers](empty-leg-posture-map.md)
- [Tests that passed locally failed on a clean CI runner](tests-failing-only-on-a-clean-runner.md)
- [Q.Rotate rejected positions longer than 1.1 m](q-rotate-wrapped-position-in-q.md)
- [Transform.HalfWayTo returned the wrong transform](transform-halfway-to-wrong-result.md)
- [Pushing from a linked worktree turned the shared repository bare](inherited-git-dir-in-worktree-hooks.md)
- [The rear femur motor hit the body](rear-femur-hits-body.md)
- [User secrets override environment variables in tests](user-secrets-override-environment.md)
- [Physical tests leak the robot's serial adapter](physical-tests-leak-the-serial-adapter.md)
- [The tip position test used the one-posture neutral map](tip-position-test-used-neutral-map.md)
- [Parallel tests stalled the real-clock cadence test](real-clock-test-stalled-by-parallel-tests.md)
- [A late status packet was read as a joint's goal position](late-status-packet-read-as-goal-position.md)
- [Parallel tests each built the leg regions](concurrent-leg-regions-builds.md)
