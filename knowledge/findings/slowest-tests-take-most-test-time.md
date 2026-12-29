# Finding

## Description

In the hardware-free test suite, the slowest 5% of tests take 95% of the summed test time, and almost all of them are in MaydayTests. Measured in Debug on 2026-12-21, while the machine was busy with other builds: 719 tests, 550 s summed test time; the slowest 36 tests took about 522 s.

They fall into three groups:

- **Leg-region builds:** the first test of each class that creates a planner pays the build ([Building the leg regions takes about 2 s](leg-regions-build-time.md); about 12 s then).
- **Echo simulations and map sweeps:** the step room at every width (54 s), sway to 200 targets (43 s), walking a minute (36 s) and the reach sweep. Most of a simulation's time is the region build its class waits for: a simulated minute of walking itself computes in about 3 s.
- **Real-clock waits:** stand-ups and sit-downs that waited their 10 s and 15 s out on the real clock, one test at a time, and the cadence test.

Profiling on an idle machine on 2026-12-29 showed that the real-clock waits cost the most wall time: of MaydayTests' 186 s, the last 141 s ran the tests of `WallClockCollection` alone, one after another, mostly waiting. Running the stand-up, sit-down and sway stop tests on a simulated clock brought MaydayTests to about 87 s (two runs; the 186 s was measured on the MAY-171 branch, with 17 more tests), with one stand-up, one goal renewal and one robot stop left on the real clock.

The last large cost was the simulation itself, repeated a million times over: finding a posture by a position hashed and compared UnitsNet lengths, every leg id or mount asked for built a new one, and one class held all simulated walks, so xUnit ran them one after another. Whole-number cells, values built once and one class per group of walks brought MaydayTests from about 80 s to about 21 s in Debug and from about 51 s to about 15 s in Release (idle machine, 2026-12-29), and all hardware-free C# tests to about 35 s.

The gate's Pester tests are then its largest step, about 65 s. They are bound by the processor, about a third of it the virus scanner's: 7, 12 and 16 workers took 71, 65 and 76 s, and starting git without its launcher and sample files changed nothing measurable. Only starting fewer processes makes them faster.

Wall time per gate step in the run of 2026-12-21:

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

Speed up the slow tests at their cause before adding gate machinery. Do not wait on the real clock for a behavior that takes a `TimeProvider`: use [`SimulatedClock`](../../Mayday/MaydayTests/Integration/Domain/MotionPlanning/Base/README.md). Put long simulations in classes of their own, so xUnit runs them in parallel. Keep UnitsNet types out of code that runs for every grid cell, neighbour or map sample. [MAY-171: Need: Mayday loads its leg regions from a saved file and builds them only when their inputs change](https://linear.app/mayday-robot/issue/MAY-171) removes the repeated region builds; [MAY-172: Need: the gate's Pester tests run in under 20 s and still test the same behavior](https://linear.app/mayday-robot/issue/MAY-172) shortens the script tests. Read the dashboard to see what is left.

Owner decision, 2026-12-29: no hard time budget that fails the gate and no pre-commit gate with a slow tier for now, because times are noisy while several sessions build at once and a budget would fail at random. Revisit after MAY-171 and MAY-172 land.

## Related Components

[scripts](../../scripts/README.md), [MaydayTests](../../Mayday/MaydayTests/README.md), [MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md)

## Related Decisions

[ADR 0006: Run quality gates locally](../../docs/adr/0006-run-quality-gates-locally.md), [Building the leg regions takes about 2 s](leg-regions-build-time.md), [Parallel tests stalled the real-clock cadence test](../root-causes/real-clock-test-stalled-by-parallel-tests.md)
