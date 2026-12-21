# Behaviors

## Overview

Mayday's behavior controllers: they decide what the robot does next and hand
it to a `MaydayMotionPlanner` (motion goals) or a `MaydayDirectMotionCommander`
(postures and tip movements). Each takes only the interfaces it uses. Despite the namespace's name, only one of them is
manual; the other two run on their own once started. Renaming the namespace to
match is planned.

## Responsibility

Decide Mayday's behavior, from terminal commands or automatically, and turn it
into postures and tip movements for the direct motion commander, or motion
goals for the motion planner.

## Public APIs

`SwayBehaviorController`, `BabyLegsBehaviorController`,
`TerminalPostureBehaviorController`, `PostureCommand`.

## Interface

All types are in namespace `Mayday.Behaviors`. Each controller implements
`RobotDomain.Behavior.BehaviorController`: `Start()` runs the behavior on the
calling thread and returns `Unit` when it ends, and `StopAsync(deadline)` asks
it to stop gracefully (see
[RobotDomain.Behavior](../../../RobotDomain/Behavior/README.md)). The
`Mayday.Robots` factory `MaydayRobotFactory` constructs them; `MaydayRobot.Start()`
calls `Start()`, and `MaydayRobot.StopAsync(deadline)` calls `StopAsync`, then
cancels the token they watch, which also stops the planner and the joint
driver (see Invariants).

| Controller | Kind | Driven by | Factory method |
|---|---|---|---|
| `SwayBehaviorController` | Automated | A periodic schedule | `CreateWithSwayBehavior` (`Program.cs`'s `Run` mode) |
| `BabyLegsBehaviorController` | Automated | A loop of random kicks | `CreateWithBabyLegsBehaviorController` (`Program.cs`'s `Train` mode) |
| `TerminalPostureBehaviorController` | Manual | Commands typed in a `Terminal` | `CreateWithTerminalPostureBehaviorController` |

Planned, not implemented: a remote-control controller driven by a gamepad or a
keyboard, as another `BehaviorController` beside the terminal and sway
controllers ([vision](../../VISION.md#can-be-remote-controlled)).

### Automated behaviors

#### `SwayBehaviorController`

Stands the robot up, then sways around where it stood up: every 5 seconds it picks
a new random lean anywhere within the measured reach budget (it shifts, tilts
and turns the thorax), a random body pose near where it stood up and a random
stance width near the default, and it walks the body toward that pose with a
slight twist. So the robot steps while it sways, but stays where it started.
File: `SwayBehaviorController.cs`.

Constructor: `(MaydayMotionPlanner motionPlanner, MaydayDirectMotionCommander
directMotionCommander, CancellationToken ct, TimeProvider timeProvider,
FatalErrorHandler fatalErrorHandler)`.

`Start()`, in order:

1. Calls `motionPlanner.Start(ct)`, so the planner starts working out its
   legs' regions before the stand-up needs them; without a goal it sends
   nothing.
2. Stands up through its own `StandUpSitDown` (in `Mayday.Domain.MotionPlanning`)
   over `directMotionCommander` and `motionPlanner`, calling
   `StandUp(token)` with the sway loop's own token, without dragging a loaded
   foot over the floor:
   - `Sitting` (2 s), the belly on the floor;
   - every tip through the air to 0.030 m below the coxa mounts, over its
     footprint at the rise width, 0.25 m (`StandUpSitDown.RiseStanceRadius`)
     (2 s);
   - the standing goal at the rise width, set again every 50 ms until the
     planner takes over (its first tick waits for the legs' regions, under
     a second when they are saved, about 12 s when they are built) and
     arriving 4 s after that; the planner raises the body over
     grounded feet that stay put;
   - the standing goal, `Motion.StandingStill`; the planner steps the feet in
     to their footprints at the default width.

   It returns once the planner holds the standing lean on feet at their
   footprints, with the standing goal still set. A stop or a cancellation of
   `ct` ends the stand-up where it is, clears its goal, and `Start()` returns
   without setting a sway goal. A `TimeoutException` (the planner did not take
   over or rise within a minute, or the feet did not step home within 15 s)
   propagates out of `Start()`.
3. Returns if a stop was requested as the stand-up ended.
4. Runs a `PeriodicScheduler` (built with `timeProvider` and
   `fatalErrorHandler`) that sets `motionPlanner.Goal` every 0.25 s
   (`SwayGoals.RenewalInterval`), well within the planner's 0.5 s goal
   timeout, until stopped or `ct` is cancelled, then returns.

`StopAsync(deadline)`, under the lock each renewal takes to set its goal,
records the stop and sets `motionPlanner.Goal` to `None`, so the planner plans
nothing further and no sway goal is set after it. The stand-up sets its
standing goal outside that lock, so one set just as the stop clears the goal
stays at most until the stand-up's next 50 ms poll sees its cancelled token
and clears it. `StopAsync` then cancels the sway loop's
own token, linked to `ct`, and polls `motionPlanner.Status.IsIdle` every 50 ms
on `timeProvider`, completing once the planner is idle (every foot down, the
body at rest) or when `deadline` is cancelled, without failing. It does not wait
for `Start()`, which returns at the end of the current 0.25 s renewal. The
planner keeps `ct` and runs until it is cancelled.

The goals come from a `SwayGoals` ([Internal](./Internal/README.md)) over
the controller's own unseeded `Random` and `ReachBudget.Measured`. Each
renewal passes it the clock's time and the planner's dead-reckoned
`Status.Pose`, and sets the `Timed<Motion>` it returns:

- **Every 5 s** (`SwayGoals.Period`) it draws a new target: a lean uniform
  over all leans within the budget (`SwayStep.RandomTarget`), so most use more
  than 0.8 of it (up to 0.016 m of shift or 0.025 rev of rotation alone); a
  body pose within 3 cm and 0.02 rev of where the sway started
  (`SwayStep.RandomBodyPose`); and a stance width within 5% of the default
  (`SwayStep.RandomStanceRadius`), which the planner clamps at the stance
  width range's 0.21 m, so the stance widens by up to about 0.011 m but
  narrows by at most 0.005 m. The goal arrives 5 s after the target is
  drawn, when the next one is, so each lean takes the whole period. Each new
  target writes `Goal lean: <xyz>, rotation <angle> rev; body: <xyz>, turn
  <angle> rev; stance width <width> cm` to the console.
- **Every renewal** the goal holds the target's lean, stance width and
  arrival time, and the twist that walks the body from its pose toward the
  target's body pose (`SwayStep.TwistToward`): at most 2 cm/s and 0.01 rev/s,
  shrinking to zero as the body nears it.

The body pose is the planner's dead-reckoned pose, summed from the twist it
achieved since it took over from idle at the stand-up's standing goal: it does
not see a foot that slips.

Sway does not sit down. To sit after a sway, a caller stops it with
`StopAsync`, which keeps the planner ticking, then calls
`StandUpSitDown.SitDown` before cancelling `ct`; the manual test below does
this.

#### `BabyLegsBehaviorController`

Sets the neutral posture, then kicks every leg tip by a small random amount
in a loop until cancelled. File: `BabyLegsBehaviorController.cs`.

Constructor: `(MaydayDirectMotionCommander directMotionCommander,
CancellationTokenSource cancelTokenSource, TimeProvider timeProvider)`. It only reads the source's
`Token`; it never cancels it.

`Start()`, in order:

1. `SetPosture(MaydayLegPosture.Neutral)` scheduled 1 s ahead, then a
   blocking 1 s `Thread.Sleep`.
2. Until stopped or the token is cancelled: calls `directMotionCommander.MoveTipPositions` with a
   random delta of up to ±0.02 m on each axis for each of the six tips, due
   immediately (0 s ahead), with no pause between kicks.

`StopAsync(deadline)` cancels the kick loop's own token, linked to the
source's, and completes when `Start()` has returned (after the current kick,
or after the neutral posture's 1 s sleep) or at the deadline. Before `Start()`,
it completes at once, and a later `Start()` sets the neutral posture and
returns without kicking.

It takes no motion planner.

### Manual behavior

#### `TerminalPostureBehaviorController`

Moves the robot into the posture named by each command typed in a terminal.
Derives from `RobotDomain.Behavior.TerminalBehaviorController<PostureCommand>`,
which owns the read-command loop. File: `TerminalPostureBehaviorController.cs`.

Constructor: `(MaydayDirectMotionCommander directMotionCommander,
MaydayStructureView structureView, Terminal terminal, CancellationToken
cancelToken, TimeProvider timeProvider)`.

`Start()`, inherited, in order:

1. Writes a blank line and `Waking up...` to the terminal and wakes up: `Sitting`,
   `SittingTall`, `Sitting`.
2. Writes the command list (`<number>: <name>`) to the terminal.
3. Until the token is cancelled, a stop is requested or `Terminal.ReadLine`
   returns `null`: prompts `Next command: `, executes the command, then writes
   the tip positions and orientations
   (`structureView.GetPositionsOf`/`GetOrientationsOf(LinkName.Tip)`) to the
   console.
4. On a stop request or the end of input, writes `Going to sleep...` and sits
   (`Sitting`, 1 s); on cancellation it returns without sitting.

`StopAsync(deadline)`, inherited, completes once `Start()` has returned or at
the deadline; a command in progress or a blocked `Terminal.ReadLine` finishes
first.

Each posture is set with `directMotionCommander.SetPosture`, scheduled 1 s
ahead and followed by a blocking 1 s `Thread.Sleep`. It takes no motion
planner.

Input is parsed with `Enum.TryParse<PostureCommand>(..., ignoreCase: true)`:
names in any case and numbers are accepted. Anything that does not parse
writes `Invalid command: '<input>'` and prompts again. A number with no
`PostureCommand` member, such as `99`, parses and moves nothing, but the tip
positions are still printed. Comma-separated names combine bitwise:
`Wake,Sleep` is 3, which is `Stand`.

#### `PostureCommand`

The commands the terminal controller accepts. Enum, file `PostureCommand.cs`.

| Command | Value | Effect |
|---|---|---|
| `Wake` | 1 | `Waking up...`, then `Sitting`, `SittingTall`, `Sitting`. |
| `Sleep` | 2 | `Going to sleep...`, then `Sitting`. |
| `Stand` | 3 | `MaydayLegPosture.Standing` |
| `StandWide` | 4 | `MaydayLegPosture.StandingWide` |
| `StandHigh` | 5 | `MaydayLegPosture.StandingHigh` |
| `Sit` | 6 | `MaydayLegPosture.Sitting` |
| `SitTall` | 7 | `MaydayLegPosture.SittingTall` |
| `Neutral` | 8 | `MaydayLegPosture.Neutral` |
| `NeutralWithBackTwist` | 9 | `MaydayLegPosture.NeutralWithBackTwist` |
| `Straight` | 10 | `MaydayLegPosture.Straight` |
| `StraightWithBackTwist` | 11 | `MaydayLegPosture.StraightWithBackTwist` |
| `NeutralWithStraightFemur` | 12 | `MaydayLegPosture.NeutralWithStraightFemur` |

## Key Concepts

Behavior controller, automated vs. terminal-driven behavior, timed posture
sequencing, sway goal (random lean within the reach budget, random body pose and stance
width near the start, twist toward the pose).

## Dependencies

`Mayday.Domain` (`MaydayMotionPlanner`, `MaydayDirectMotionCommander`,
`MaydayStructureView`, `MaydayLegPosture`, `Motion`,
`MaydayStructureSet`, `StandUpSitDown`), `RobotDomain` (`BehaviorController`,
`TerminalBehaviorController`, `PeriodicScheduler`, `FatalErrorHandler`,
`Timed`, `Transform`, `Xyz`, `LinkName`), `Generic` (`Terminal`, through
`RobotDomain`'s reference), `UnitsNet` and the `LanguageExt.Sys` package.
No code here uses `Mayday.DataAccess`.

## Dependency Rules

Behavior selects goals; motion planning and device communication belong to their own layers.

This is the intended rule, not yet the current state. Only
`SwayBehaviorController` sets goals (`motionPlanner.Goal`), through its
stand-up and then its own renewals. Its stand-up still moves the legs through
the air directly with a `MaydayDirectMotionCommander` (in `StandUpSitDown`),
and `TerminalPostureBehaviorController` and `BabyLegsBehaviorController`
command the legs directly, with `SetPosture` and `MoveTipPositions`.

## Invariants

- Cancelling the token (by `MaydayRobot.StopAsync` after the graceful stop, or
  at once by `MaydayRobot.StopNow()`) asks the behavior to shut down; it is
  not an emergency stop. The behavior's loop finishes its current step first,
  and that wait is intended.
- When composed by `MaydayRobotFactory`, the same `CancellationTokenSource`
  also drives `PeriodicallyBatchedJointDriver`, the only path to the servos.
  Cancelling it therefore ends the goal writes within one 20 ms period: the
  robot holds its last commanded position, and postures the behavior still
  sets never reach the servos.
- `StopAsync` is the graceful stop: each controller ends its own loop and
  leaves the robot's token, and with it the planner and joint loops, to the
  caller, which cancels it after `StopAsync` completes. Only sway clears a
  planner goal.
- Every `Start()` blocks the calling thread until its behavior ends. The token
  and a stop request are checked only between steps: a kick, a sway renewal
  (0.25 s) or a terminal command. The terminal and baby-legs wake-up sequences
  run before any check, so after a stop during wake-up `Start()` still blocks
  until their sleeps end (terminal 3 s, baby legs 1 s); the terminal controller
  then also sits (1 s). Sway's stand-up waits on the sway loop's token, so a
  stop or cancellation ends it at once, leaving the legs where the last command
  sent them: a stop before `Start()` still sets `Sitting` first.
- The terminal controller waits in `Terminal.ReadLine()` for each command,
  and re-prompts after invalid input without checking the token, but checking
  for a stop request: a cancel ends `Start()` only after the next line, or
  when `ReadLine` returns `null`.
- Terminal and baby-legs posture sequences are timed: each posture is
  scheduled 1 s ahead and the next one is not set until that second has passed.
- `SwayBehaviorController` moves the legs directly only during the stand-up,
  while the planner has no goal and the belly carries the body; from the
  standing goal on it changes only `motionPlanner.Goal`. No loaded foot slides:
  the feet move only through the air, and the planner raises the body over
  grounded feet (on the echo structure they move at most 0.0020 m sideways
  while it rises).
- Sway goals stay within the measured reach budget (R0 = 0.025 rev,
  T0 = 0.016 m), around its centre, `Motion.StandingStill`'s lean: each goal is
  a fresh target drawn within it, so goals never drift. The planner's clamp,
  which would write a console line, is a safety net the sway does not rely on;
  the echo twin below checks that it keeps every goal.
- The sway does not drift away: each body pose is a fresh target within 3 cm
  and 0.02 rev of where the sway started, and the twist heads straight at it
  and slows as it nears it, so the dead-reckoned pose stays within that range
  (plus the twist ramp's lag). Foot slip, which dead reckoning cannot see, can
  still move the robot.
- A sway goal's twist is renewed every 0.25 s, so the planner's 0.5 s goal
  timeout never zeroes it while the sway runs.
- `BabyLegsBehaviorController` needs a commander that supports
  `MoveTipPositions`: `DefaultMaydayDirectMotionCommander` throws
  `NotSupportedException`, so the factory gives it a
  `StepByStepLearningMaydayDirectMotionCommander`.
- An exception in a sway period goes to the injected `FatalErrorHandler`; if
  the handler returns, the sway ends. Exceptions in the other controllers
  propagate out of `Start()`.

## Side Effects

- All three move the real robot through the direct motion commander, and sway
  also through the motion planner, when composed by
  `MaydayRobotFactory`, which opens the Dynamixel port.
- `SwayBehaviorController` starts the planner's tracking loop, which runs on a
  thread-pool thread until `ct` is cancelled. Its `PeriodicScheduler` raises
  the process priority to `High` and requests the high-resolution Windows
  timer (on first use of the type). The scheduler busy-waits
  (`Thread.SpinWait`) through each period, so the calling thread keeps a CPU
  core busy for as long as the sway runs, as does the planner's tracking loop.
  It writes each new sway target (lean, body pose and stance width, every
  5 s) to the console, and the scheduler writes
  `Action exceeded time slot ...` when a period overruns.
- `BabyLegsBehaviorController` kicks without pausing; any rate limit comes
  from the commander (`StepByStepLearningMaydayDirectMotionCommander` sleeps 1 s after
  each movement).
- `TerminalPostureBehaviorController` reads from and writes to its `Terminal`,
  and writes tip positions and orientations to the console, not the terminal.
- The terminal and baby-legs controllers block their thread with
  `Thread.Sleep` during posture steps; sway's stand-up blocks it on timed
  waits on `timeProvider`.

## Architectural Constraints

Avoid constructing concrete actuator hardware inside controllers; `Mayday.Robots` composes dependencies.

## Common Pitfalls

- [Physical runs](../../../knowledge/pitfalls/physical-runs.md); do not assume a behavior test is hardware-free.
- The namespace name says "manual", but `SwayBehaviorController` and
  `BabyLegsBehaviorController` run without input once started. A rename is
  planned.

## Verification

- Run: `dotnet build Mayday\Mayday\Mayday.csproj`.
  [Integration/Behaviors](../../MaydayTests/Integration/Behaviors/README.md)
  starts each controller on an echo structure, with the sway and baby-legs
  `StopAsync` (the terminal controller's stop is tested in
  [RobotDomainTests](../../../RobotDomainTests/Unit/Behavior/README.md)), and
  has the sway's echo twin and a manual test that runs `SwayBehaviorController`
  on the robot, stops it with `StopAsync` and sits it down through
  `StandUpSitDown.SitDown` (a sit-down failure is written to the console, not
  thrown); the sway's echo tests stand up for real and wait up to a minute for
  the planner's regions. `StandUpSitDown` itself is tested in
  [Integration/Domain/MotionPlanning](../../MaydayTests/Integration/Domain/MotionPlanning/README.md).
  `SwayStep`, the sway's goal step, has unit tests in
  [Unit/Behaviors/Internal](../../MaydayTests/Unit/Behaviors/Internal/README.md).
- `MaydayTests.Integration.MaydayRobotTests` starts the terminal, baby-legs
  and sway robots on a background task, awaits `StopAsync(2 s)` after 0.5 s
  and returns without waiting for `Start()`. The robot stops being driven when
  `StopAsync` cancels the token, but the terminal and baby-legs `Start()` keep
  running on their thread until the wake-up's sleeps end. Their only check is
  that nothing throws on the test thread. These tests are `PhysicalRobotFact`
  and move the robot: run them only after the operator confirms the robot, port
  and operating conditions. Its echo test stops a hand-built sway robot once
  it sways after standing up.

## Related ADRs

[Stable abstractions](../../../docs/adr/0001-stable-robot-abstractions.md), [behaviors stop gracefully](../../../docs/adr/0019-behaviors-stop-gracefully.md).

## Related Findings

[PeriodicScheduler constructed inside domain classes](../../../knowledge/findings/scheduler-constructed-inside-domain-classes.md) (`SwayBehaviorController` builds its own scheduler), [Lean reach budget](../../../knowledge/findings/lean-reach-budget.md) (the sway's targets lie within it), [StandingWide outside the hard regions](../../../knowledge/findings/standing-wide-outside-hard-regions.md) (why the feet go to their footprints before the planner takes over), [Leg regions build time](../../../knowledge/findings/leg-regions-build-time.md) (why sway starts the planner before standing up, and why the stand-up waits for it to take over).

## Related Root Causes

None recorded.

## Related Lessons Learned

None recorded.

## Related Failed Attempts

[Sway as a random walk within half the reach budget](../../../knowledge/failed-attempts/sway-random-walk-within-half-budget.md).
