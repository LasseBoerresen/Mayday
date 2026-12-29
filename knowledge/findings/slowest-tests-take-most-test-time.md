# Finding

## Description

In the hardware-free test suite, the slowest 5% of tests take 95% of the summed test time, and almost all of them are in MaydayTests. Measured in Debug on 2026-12-21, while the machine was busy with other builds: 719 tests, 550 s summed test time; the slowest 36 tests took about 522 s.

They fall into three groups:

- **Leg-region builds:** the first test of each class that creates a planner pays the build ([Building the leg regions takes about 12 s](leg-regions-build-time.md)).
- **Long echo simulations:** the step room at every width (54 s), sway to 200 targets (43 s), walking a minute (36 s), stand-up and sit-down sequences, and the reach sweep.
- **Real-clock waits:** the cadence test and behavior stop tests that wait on real timeouts.

Wall time per gate step in the same run:

| Step | Wall time |
|---|---|
| Build | 12 s |
| GenericTests | 4 s |
| RobotDomainTests | 7 s |
| DynamixelTests | 4 s |
| MaydayTests | 237 s |
| TestSupportTests | 4 s |
| EllieMainTests | 5 s |

## Why It Matters

The turn-end gate runs these tests at the end of every turn, so MaydayTests sets how long a turn waits. Speeding up the rest of the suite barely helps; a few dozen tests decide it.

Times are noisy while several sessions build at once, so one run's numbers are a rough guide, not a baseline.

## Evidence

- Gate run in Debug, hardware-free, 2026-12-21, read from the TRX results of each test project (measured while building [MAY-163: Need: Automated tests are faster](https://linear.app/mayday-robot/issue/MAY-163)).
- Since MAY-163, every gate run appends its step, test-project (turn-end gate only) and slow-test (0.1 s or more) times to `<git common dir>/gate-timings/history.jsonl` and rewrites `dashboard.html` there (`scripts/test-timings.ps1`). The dashboard charts step and project times over the runs still in the history, at most the last 60 per gate, and lists the slowest 5% of the latest run's slow tests.

## Recommendation

Speed up the slow tests at their cause before adding gate machinery. [MAY-171: Need: Mayday loads its leg regions from a saved file and builds them only when their inputs change](https://linear.app/mayday-robot/issue/MAY-171) removes the repeated region builds; [MAY-172: Need: the gate's Pester tests run in under 20 s and still test the same behavior](https://linear.app/mayday-robot/issue/MAY-172) shortens the script tests. Read the dashboard to see what is left.

Owner decision, 2026-12-29: no hard time budget that fails the gate and no pre-commit gate with a slow tier for now, because times are noisy while several sessions build at once and a budget would fail at random. Revisit after MAY-171 and MAY-172 land.

## Related Components

[scripts](../../scripts/README.md), [MaydayTests](../../Mayday/MaydayTests/README.md), [MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md)

## Related Decisions

[ADR 0006: Run quality gates locally](../../docs/adr/0006-run-quality-gates-locally.md), [Building the leg regions takes about 12 s](leg-regions-build-time.md), [Parallel tests stalled the real-clock cadence test](../root-causes/real-clock-test-stalled-by-parallel-tests.md)
