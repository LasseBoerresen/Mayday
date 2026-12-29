# Findings

Record important, evidence-backed discoveries that have not necessarily caused a failure. Copy [the finding template](../../templates/finding-template.md); cite code, tests, or historical notes, mark uncertain conclusions as such, and link affected components and decisions. Add significant findings here and to the [index](../INDEX.md).

## Entries

- [The slowest 5% of tests take 95% of the test time](slowest-tests-take-most-test-time.md)
- [StandingWide puts the tips outside the hard regions](standing-wide-outside-hard-regions.md)
- [Building the leg regions takes about 12 s; loading saved ones about 0.3 s](leg-regions-build-time.md)
- [The coverage ratchet pairs lines by diff alignment](coverage-ratchet-pairs-lines-by-diff-alignment.md)
- [Each leg has room to step about 9 cm in every direction on the default map](leg-step-room.md)
- [Lean reach budget: 0.025 rev and 0.016 m, set by the posture map](lean-reach-budget.md)
- [MaydayDomain referenced Dynamixel (resolved)](mayday-domain-hardware-reference.md)
- [PeriodicScheduler is constructed inside four production classes](scheduler-constructed-inside-domain-classes.md)
- [PeriodicScheduler.Wait ignores cancellation](periodic-scheduler-wait-ignores-cancellation.md)
- [PeriodicScheduler cannot be stepped under a fake clock](periodic-scheduler-not-steppable-under-fake-time.md)
- [Posture map lookups are accurate to about 1 cm](posture-map-accuracy.md)
- [The model and the robot disagreed on the right coxa direction (resolved, ADR 0013)](right-coxa-direction-mismatch.md)
- [Worktrees share the main checkout's hooks](absolute-hooks-path-shared-by-worktrees.md)
- [Claude Code background tasks and hooks](claude-code-background-tasks-and-hooks.md)
- [$PSScriptRoot is empty in a script's parameter defaults under Windows PowerShell](psscriptroot-empty-in-param-defaults.md)
- [Onboard charger and BMS candidates](onboard-charger-and-bms-candidates.md)
- [The Dynamixel SDK takes any status packet from a servo as the answer to a single read](dynamixel-sdk-single-read-accepts-any-status-packet.md)
- [`exit` in a script called with `&` ends only that script](exit-in-a-script-called-with-ampersand.md)
