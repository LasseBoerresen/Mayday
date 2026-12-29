using System.Numerics;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using Microsoft.Extensions.Time.Testing;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class TrackingMaydayMotionPlannerTests
{
    // Test limits, not the measured ones, around the standing-still lean.
    static readonly ReachBudget Budget = new(
        Angle.FromRevolutions(0.05), Length.FromCentimeters(4), Motion.StandingStill.Lean.Xyz);

    static TrackingMaydayMotionPlanner CreatePlanner() =>
        MaydayTestObjectMother.CreatePlannerWithDefaultMap(
            MaydayTestObjectMother.CreateEchoStructureWithDefaultMap(), TimeProvider.System, Budget);

    static Timed<Motion> TimedLean(Q rotation, Xyz shift) =>
        new(
            ArrivalTime: DateTimeOffset.UnixEpoch.AddSeconds(2),
            IssueTime: DateTimeOffset.UnixEpoch,
            Target: Motion.StandingStill with
            {
                Lean = new Transform(Motion.StandingStill.Lean.Xyz + shift, rotation),
            });

    [Fact]
    public void GivenGoalWithinBudget_WhenSetGoal_ThenGoalReadsBackAsTheSameInstance()
    {
        // Given
        var planner = CreatePlanner();
        var goal = TimedLean(Q.FromAxisAngle(Vector3.UnitX, Angle.FromRevolutions(0.02)), new Xyz(0.01, 0, 0));

        // When
        planner.Goal = goal;

        // Then
        Assert.Same(goal, planner.Goal.IfNone(() => throw new InvalidOperationException("No goal.")));
    }

    [Fact]
    public void GivenGoalOverBudget_WhenSetGoal_ThenGoalAndPlanHoldTheClampedMotion()
    {
        // Given
        var planner = CreatePlanner();
        // 0.04 rev of pitch uses 0.8 and 2 cm of lift 0.5 of the budget: 1.3 in all.
        var goal = TimedLean(Q.FromAxisAngle(Vector3.UnitY, Angle.FromRevolutions(0.04)), new Xyz(0, 0, 0.02));
        var expectedLean = new Transform(
            Motion.StandingStill.Lean.Xyz + new Xyz(0, 0, 0.02 / 1.3),
            Q.FromAxisAngle(Vector3.UnitY, Angle.FromRevolutions(0.04 / 1.3)));

        // When
        planner.Goal = goal;

        // Then
        var goalRead = planner.Goal.IfNone(() => throw new InvalidOperationException("No goal."));
        AssertLeanEqual("goal", expectedLean, goalRead.Target.Lean);
        Assert.Equal(goal.ArrivalTime, goalRead.ArrivalTime);
        Assert.Equal(goal.IssueTime, goalRead.IssueTime);

        var budgetUsed = Budget.Of(goalRead.Target.Lean);
        Assert.True(Math.Abs(budgetUsed - 1.0) < 1e-5, $"Expected the goal to use the whole budget, got {budgetUsed}");

        var plan = planner.Plan.IfNone(() => throw new InvalidOperationException("No plan."));
        Assert.Equal(goalRead, plan.At(DateTimeOffset.MinValue));
    }

    [Fact]
    public void GivenGoal_WhenSetGoalToNone_ThenNoGoalAndNoPlan()
    {
        // Given
        var planner = CreatePlanner();
        planner.Goal = TimedLean(Q.Unit, Xyz.Zero);

        // When
        planner.Goal = Option<Timed<Motion>>.None;

        // Then
        Assert.True(planner.Goal.IsNone);
        Assert.True(planner.Plan.IsNone);
    }

    [Fact]
    public void GivenNewPlanner_WhenReadStatus_ThenIsIdle()
    {
        // Given
        var planner = CreatePlanner();

        // When
        var status = planner.Status;

        // Then
        Assert.True(status.IsIdle);
        Assert.True(status.Legs.IsNone);
    }

    [Fact]
    public void GivenIdlePlanner_WhenSetGoal_ThenStatusIsNotIdleAtOnce()
    {
        // Given
        var planner = CreatePlanner();

        // When
        planner.Goal = TimedLean(Q.Unit, Xyz.Zero);

        // Then
        Assert.False(planner.Status.IsIdle);
    }

    [Fact]
    public void GivenLegsStillOnTheirWay_WhenTick_ThenSendsNothingAndReportsSeedingUntilTheyArrive()
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = new RecordingMaydayStructure(MaydayTestObjectMother.CreateEchoStructureWithDefaultMap());
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill);
        var arrival = TimeSpan.FromSeconds(1);
        structure.SetPostureForAllLegs(clock.ScheduleIn(MaydayLegPosture.StandingWide, arrival));
        var sentBefore = structure.SentTips.Count;
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Goal = clock.ScheduleIn(Motion.StandingStill, arrival);

        // When
        clock.Advance(arrival - TimeSpan.FromMilliseconds(50));
        planner.TickOnce();
        var whileArriving = (planner.Status, Sent: structure.SentTips.Count - sentBefore);
        clock.Advance(TimeSpan.FromMilliseconds(50));
        planner.TickOnce();

        // Then
        Assert.True(whileArriving.Status.IsSeeding);
        Assert.False(whileArriving.Status.IsIdle);
        Assert.Equal(0, whileArriving.Sent);
        Assert.False(planner.Status.IsSeeding);
        Assert.Equal(1, structure.SentTips.Count - sentBefore);
    }

    [Fact]
    public void GivenPlannerWaitingForTheLegs_WhenGoalCleared_ThenIsIdleAtOnce()
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(clock.ScheduleIn(MaydayLegPosture.StandingWide, TimeSpan.FromSeconds(1)));
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Goal = clock.ScheduleIn(Motion.StandingStill, TimeSpan.FromSeconds(1));
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();
        var seeding = planner.Status.IsSeeding;

        // When
        planner.Goal = Option<Timed<Motion>>.None;

        // Then
        Assert.True(seeding);
        Assert.True(planner.Status.IsIdle);
        Assert.False(planner.Status.IsSeeding);
    }

    [Fact]
    public void GivenFeetAtTheirFootprints_WhenTickStandingStill_ThenStatusReportsTheGoalAndEveryLegGrounded()
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill);
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);

        // When
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();

        // Then
        var status = planner.Status;
        Assert.Equal(Motion.StandingStill.Twist, status.CommandedTwist);
        Assert.Equal(Motion.StandingStill.StanceRadius, status.CommandedStanceWidth);
        Assert.False(status.TwistClamped);
        Assert.True(status.AppliedLean.IsSome);
        Assert.True(status.TickDuration > TimeSpan.Zero);
        var legs = status.Legs.IfNone(() => throw new InvalidOperationException("No leg status."));
        foreach (var legId in MaydayLegId.AllLegIds)
        {
            Assert.Equal(MaydayPlannerStatus.Phase.Grounded, legs[legId].Phase);
            Assert.Equal(0, legs[legId].SwingProgress);
            Assert.True(legs[legId].RemainingTravel > Length.Zero, $"{legId} has no travel left.");
        }
    }

    [Fact]
    public void GivenPlannerThatTurnedIdleAfterStanding_WhenSetGoal_ThenHasNoAppliedLeanUntilItTakesOverAgain()
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill);
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();
        planner.Goal = Option<Timed<Motion>>.None;
        for (var tick = 0; tick < 20 && !planner.Status.IsIdle; tick++)
        {
            clock.Advance(TrackingMaydayMotionPlanner.Tick);
            planner.TickOnce();
        }

        Assert.True(planner.Status.IsIdle, "The planner did not turn idle.");
        Assert.True(planner.Status.AppliedLean.IsSome);

        // When
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);
        var leanBeforeTakingOver = planner.Status.AppliedLean;
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();

        // Then
        Assert.True(leanBeforeTakingOver.IsNone, "The lean of the last walk is still reported.");
        Assert.True(planner.Status.AppliedLean.IsSome, "No lean once the planner took over again.");
    }

    [Fact]
    public void GivenFeetStandingOutsideTheirHardRegions_WhenTick_ThenSendsThemAnywayAndFlagsThem()
    {
        // Given
        // StandingWide puts every tip inside its footprint, in coverage but outside its leg's hard region. A foot that
        // lifts this tick to step in has not moved yet.
        FakeTimeProvider clock = new();
        var structure = new RecordingMaydayStructure(MaydayTestObjectMother.CreateEchoStructureWithDefaultMap());
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.StandingWide));
        var wideTips = structure.GetCommandedTipPositions().Target;
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);

        // When
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();

        // Then
        var sent = Assert.Single(structure.SentTips).Target;
        var legs = planner.Status.Legs.IfNone(() => throw new InvalidOperationException("No leg status."));
        foreach (var legId in MaydayLegId.AllLegIds)
        {
            TestObjectFactory.AssertXyzEqual(legId.ToString(), wideTips[legId], sent[legId], Length.FromMillimeters(0.1));
            Assert.True(legs[legId].OutsideHardRegion, $"{legId} is not flagged.");
        }
    }

    [Fact]
    public void GivenFeetStandingOutsideTheirHardRegions_WhenWalkingAndLeaning_ThenTheBodyStopsAndTheLeanIsHeld()
    {
        // Given: at the standing height, every tip nearer the body than its hard region, so no foot has travel left.
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(
            structure, Motion.StandingStill with { StanceRadius = Length.FromMeters(0.16) });
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill with
        {
            Twist = new Twist(new XyzSpeed(Speed.FromCentimetersPerSecond(3), Speed.Zero, Speed.Zero), RpySpeed.Zero),
            Lean = Motion.StandingStill.Lean + Transform.FromXyz(new Xyz(0.01, 0, 0)),
        });

        // When
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();

        // Then
        var status = planner.Status;
        Assert.Equal(0, status.BodySpeedFactor);
        Assert.Equal(MaydayPlannerStatus.Limit.Reach, status.LimitedBy);
        Assert.True(status.LimitingLeg.IsSome);
        Assert.True(status.LeanHeld);
    }

    [Fact]
    public void GivenFeetAtTheirFootprintsStandingStill_WhenTick_ThenNothingLimitsTheBodyOrHoldsTheLean()
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill);
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        planner.Goal = Timed<Motion>.Passed(Motion.StandingStill);

        // When
        clock.Advance(TrackingMaydayMotionPlanner.Tick);
        planner.TickOnce();

        // Then
        var status = planner.Status;
        Assert.Equal(1, status.BodySpeedFactor);
        Assert.Equal(MaydayPlannerStatus.Limit.None, status.LimitedBy);
        Assert.True(status.LimitingLeg.IsNone);
        Assert.False(status.LeanHeld);
    }

    [Fact]
    public void GivenLegsCommandedToStandTilted_WhenFirstTick_ThenTheAppliedLeanFitsTheirTips()
    {
        // Given
        FakeTimeProvider clock = new();
        var tilted = new Transform(
            new Xyz(0, 0, 0.09),
            Q.FromRpy(new Rpy(Angle.FromRevolutions(0.01), Angle.FromRevolutions(-0.015), Angle.Zero)));
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill with { Lean = tilted });
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        // Arriving so late that one tick barely moves the lean toward the goal.
        planner.Goal = clock.ScheduleIn(Motion.StandingStill, TimeSpan.FromSeconds(1000));

        // When
        clock.Advance(TimeSpan.FromMilliseconds(50));
        planner.TickOnce();

        // Then
        // The tips stand where the posture map puts them, to about 1 cm, which tilts their plane by up to a few
        // thousandths of a revolution.
        var applied = planner.Status.AppliedLean.IfNone(() => throw new InvalidOperationException("No lean."));
        TestObjectFactory.AssertXyzEqual("lean position", tilted.Xyz, applied.Xyz, Length.FromMillimeters(3));
        var rotationError = (applied - tilted).Q.Angle;
        Assert.True(
            rotationError < Angle.FromRevolutions(0.005),
            $"The fitted lean is {rotationError.Revolutions:F4} rev off the commanded tilt.");
    }

    [Fact]
    public void GivenGoalSetAgainBeforeTheTimeout_WhenTicking_ThenTheTimeoutCountsFromTheLastSet()
    {
        // Given
        FakeTimeProvider clock = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        MaydayTestObjectMother.StandAtFootprints(structure, Motion.StandingStill);
        var planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, clock);
        var ticks = new WalkingGoalRenewer(planner, clock);
        var walking = Motion.StandingStill with
        {
            Twist = new Twist(
                new XyzSpeed(Speed.FromCentimetersPerSecond(1), Speed.Zero, Speed.Zero), RpySpeed.Zero),
        };
        planner.Goal = clock.ScheduleIn(walking, TimeSpan.Zero);
        ticks.TickFor(TimeSpan.FromSeconds(0.45));
        planner.Goal = clock.ScheduleIn(walking, TimeSpan.Zero);

        // When
        ticks.TickFor(TimeSpan.FromSeconds(0.5));
        var justBefore = planner.Status;
        ticks.TickFor(TimeSpan.FromSeconds(0.1));

        // Then
        Assert.False(justBefore.TimedOut);
        Assert.True(planner.Status.TimedOut);
    }

    static void AssertLeanEqual(TestId id, Transform expected, Transform actual)
    {
        TestObjectFactory.AssertXyzEqual(id, expected.Xyz, actual.Xyz, Length.FromMillimeters(0.01));
        Assert.True(
            actual.Q.IsOrientationAlmostEqual(expected.Q),
            TestObjectFactory.TestMessage(id, expected.Q, actual.Q));
    }
}
