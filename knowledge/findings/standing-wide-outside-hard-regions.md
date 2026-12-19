# Finding

## Description

`MaydayLegPosture.StandingWide` puts every tip 7.5 to 8.4 cm inside its footprint, in its leg's coverage but outside its [`LegRegions`](../../Mayday/Mayday/Domain/MotionPlanning/Internal/Gait/README.md) hard region. The walking core starts no swing outside the hard region, so a planner seeded from `StandingWide` cannot lift those feet to bring them home.

## Why It Matters

Sway's wake-up ends in `StandingWide`, and since MAY-121 Step 5c the tracking planner takes over from the legs' commanded goals. Seeded there, it would hold six feet it cannot step, sending each target anyway and flagging it as `OutsideHardRegion` every tick. Any behavior that hands a direct-commander posture to the planner has the same problem unless that posture's tips lie in the hard regions.

## Evidence

- Measured on echo joints while building Step 5c: the `StandingWide` tips lie 7.5 to 8.4 cm inside the footprints ([design, Seeding](../../docs/designs/may-121-reactive-stepping.md)).
- `GivenFeetStandingOutsideTheirHardRegions_WhenTick_ThenSendsThemAnywayAndFlagsThem` in `TrackingMaydayMotionPlannerTests` pins what the planner does with such feet: sends them and flags them.
- Fix in `a38b755` (`feat: the tracking planner steps`): `SwayBehaviorController`'s wake-up ends by sliding every tip onto its footprint through the direct commander (`Stance.GetTipPositionsInThoraxFrameFor`), so the wake-up takes 3 s instead of 2 s. `WalkingPropertyTests` runs sway's sequence (sitting, `StandingWide`, footprints, then a minute of leans) on echo.
- On the robot, the manual sway test (`GivenSittingRobot_WhenSwayingForAMinute_…`, 2026-12-19) logged no hard-region warning while swaying.

## Recommendation

End any direct-commander hand-over on the footprints (or elsewhere in the hard regions) before the planner seeds. Check a new named posture against `LegRegions.InHard` before using it as a hand-over pose.

## Related Components

[MotionPlanning](../../Mayday/Mayday/Domain/MotionPlanning/README.md), [Behaviors](../../Mayday/Mayday/Behaviors/README.md)

## Related Decisions

[ADR 0022: Mayday walks by reactive stepping](../../docs/adr/0022-mayday-walks-by-reactive-stepping.md)
