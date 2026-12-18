using System.Numerics;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Structures;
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
        CreatePlanner(MaydayTestObjectMother.CreateEchoStructureWithDefaultMap());

    static TrackingMaydayMotionPlanner CreatePlanner(MaydayStructure structure) =>
        new(structure, TimeProvider.System, new RecordingFatalErrorHandler(), Budget);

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
    public void GivenEchoStructure_WhenSetOnePostureForAllLegs_ThenEveryLegTakesIt()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = CreatePlanner(structure);

        // When
        planner.SetPosture(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.StandingWide));

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.StandingWide, posture));
    }

    [Fact]
    public void GivenEchoStructure_WhenSetAPosturePerLeg_ThenEachLegTakesItsOwn()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = CreatePlanner(structure);
        var postures = new MaydayStructurePosture(
            RF: MaydayLegPosture.Standing,
            RC: MaydayLegPosture.StandingWide,
            RB: MaydayLegPosture.StandingHigh,
            LF: MaydayLegPosture.Sitting,
            LC: MaydayLegPosture.SittingTall,
            LB: MaydayLegPosture.Neutral);

        // When
        planner.SetPosture(Timed<MaydayStructurePosture>.Passed(postures));

        // Then
        Assert.Equal(postures.ToSet(), structure.GetPostures());
    }

    [Fact]
    public void GivenTipPositionsOfAnotherPosture_WhenSetTipPositionsForLegs_ThenEveryTipMovesThere()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var planner = CreatePlanner(structure);
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.StandingWide));
        var tipPositions = structure.GetPositionsOf(LinkName.Tip);
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Standing));

        // When
        planner.SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>>.Passed(tipPositions));

        // Then
        var actual = structure.GetPositionsOf(LinkName.Tip);
        foreach (var (expectedTip, actualTip) in tipPositions.Zip(actual))
            TestObjectFactory.AssertXyzEqual("tip", expectedTip, actualTip, Length.FromCentimeters(1));
    }

    [Fact]
    public void GivenEchoStructure_WhenMoveTipPositions_ThenThrowsNotSupported()
    {
        // Given
        var planner = CreatePlanner();
        var tipDeltas = MaydayStructureSet<Xyz>.FromSingle(new Xyz(0.01, 0, 0));

        // When
        void MoveTips() => planner.MoveTipPositions(Timed<MaydayStructureSet<Xyz>>.Passed(tipDeltas));

        // Then
        Assert.Throws<NotSupportedException>(MoveTips);
    }

    static void AssertLeanEqual(TestId id, Transform expected, Transform actual)
    {
        TestObjectFactory.AssertXyzEqual(id, expected.Xyz, actual.Xyz, Length.FromMillimeters(0.01));
        Assert.True(
            actual.Q.IsOrientationAlmostEqual(expected.Q),
            TestObjectFactory.TestMessage(id, expected.Q, actual.Q));
    }
}
