# Mayday walking core building blocks

## Overview

The pure, clock-free pieces the walking core of
[Mayday.Domain.MotionPlanning](../../README.md) is built from (namespace
`Mayday.Domain.MotionPlanning.Internal.Gait`), following Step 4 of the
[MAY-121 reactive stepping design](../../../../../../docs/designs/may-121-reactive-stepping.md).
Each takes its inputs and returns values: none reads a clock, holds a
schedule or touches a leg. Time arrives as a `TimeSpan` (or seconds), and the
caller owns the ticking. Nothing outside `Mayday.Domain.MotionPlanning` uses
them yet.

## Responsibility

Smooth motion profiles, the ground's motion under a twist, swing paths, step
lengths, lean fitting, where each leg can put its foot, and the walking
state.

## Interface

Each heading below is one type; the line under it says what it is for.
Lengths and positions are in the ground frame unless a member says leg frame
or thorax frame.

### `MinimumJerk`, `AxisState`

A minimum-jerk motion along one axis: from a start position, velocity and
acceleration (`AxisState`) to an end position at rest, over a duration. Its
acceleration changes continuously, so a motion re-planned from a sampled state
has no jump in position, velocity or acceleration. Started from rest it peaks
at 15/8 of its average speed, halfway. Plain doubles, in whatever unit the
caller uses. File: `MinimumJerk.cs`.

| Member | What it does |
|---|---|
| `AxisState.RestingAt(position)` | A state at rest. |
| `AtRest(position)` | Already at rest: every sample is that position at rest, duration zero. |
| `From(start, end, durationSeconds)` | The motion from `start` to `end`. Throws `ArgumentOutOfRangeException` for a duration of zero or less. |
| `End`, `DurationSeconds` | Where and when it ends. |
| `Sample(timeSeconds)` | The state at that time; before zero, the start; at or after the duration, the end at rest. |

## Invariants

- Every type is immutable and clock-free; a `TimeSpan` passed in is the only
  time it knows.
- Angles in revolutions where they are read by people; `MinimumJerk` and the
  ramp's yaw axis compute in plain doubles (radians per second for yaw).

## Side Effects

- None.

## Verification

- Unit: [`MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait`](../../../../../MaydayTests/Unit/Domain/MotionPlanning/Internal/Gait/README.md).
