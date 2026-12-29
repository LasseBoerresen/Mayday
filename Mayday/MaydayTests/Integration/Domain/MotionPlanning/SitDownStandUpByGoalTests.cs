using System.Numerics;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using Microsoft.Extensions.Time.Testing;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Sits an echo Mayday down and stands it up through the planner's goal alone, and checks where the looked-up postures
/// put the tips.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class SitDownStandUpByGoalTests(ITestOutputHelper output)
{
    // The posture map's lookup error at the footprints, about 0.002 m on echo, with margin.
    static readonly Length LargestSlide = Length.FromMeters(0.003);

    static readonly Length LeanTolerance = Length.FromMeters(0.001);

    // Long enough to step out, sink or rise 0.09 m at the lean shift rate, and step home.
    static readonly TimeSpan MoveTime = TimeSpan.FromSeconds(20);

    [Fact]
    public void GivenStandingAtTheDefaultWidth_WhenTheGoalSitsAndThenStands_ThenTheFeetStepOutAndHomeAndNoGroundedFootSlides()
    {
        // Given
        EchoRobot robot = new(s => MaydayTestObjectMother.StandAtFootprints(s, Motion.StandingStill));

        // When
        robot.MoveTo(Motion.Sitting);

        // Then
        robot.AssertStandsAt(Motion.Sitting, WalkingParameters.Default.LowStanceWidth);

        // When
        robot.MoveTo(Motion.StandingStill);

        // Then
        robot.AssertStandsAt(Motion.StandingStill, Motion.StandingStill.StanceRadius);
        output.WriteLine($"Grounded feet slid at most {robot.FarthestSlide.Meters:F4} m.");
        Assert.True(robot.FarthestSlide <= LargestSlide, $"A grounded foot slid {robot.FarthestSlide.Meters:F4} m.");
    }

    [Fact]
    public void GivenSitting_WhenATwistIsSet_ThenTheBodyDoesNotWalk()
    {
        // Given
        EchoRobot robot = new(s => MaydayTestObjectMother.StandAtFootprints(s, Motion.StandingStill));
        robot.MoveTo(Motion.Sitting);

        // When
        robot.MoveTo(Motion.Sitting with { Twist = EchoWalk.TwistOf(xCmPerS: 3) });

        // Then
        Assert.True(robot.Planner.Status.TwistClamped);
        Assert.Equal(Length.Zero, robot.Planner.Status.Pose.Xyz.Length);
        robot.AssertStandsAt(Motion.Sitting, WalkingParameters.Default.LowStanceWidth);
    }

    public record StartInput(TestId Id, MaydayLegPosture Start, Motion Goal)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<StartInput> DataFor_GivenLegsInAStartPosture_WhenTheGoalSitsOrStands_ThenTheFeetStepIntoReachAndTheBodyGetsThere()
    {
        TheoryData<StartInput> data = [];
        foreach (var (name, start) in new[]
                 {
                     (nameof(MaydayLegPosture.Sitting), MaydayLegPosture.Sitting),
                     (nameof(MaydayLegPosture.SittingTall), MaydayLegPosture.SittingTall),
                     (nameof(MaydayLegPosture.StandingWide), MaydayLegPosture.StandingWide),
                     (nameof(MaydayLegPosture.Neutral), MaydayLegPosture.Neutral),
                 })
        {
            data.Add(new StartInput($"{name}, to sitting", start, Motion.Sitting));
            data.Add(new StartInput($"{name}, to standing", start, Motion.StandingStill));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenLegsInAStartPosture_WhenTheGoalSitsOrStands_ThenTheFeetStepIntoReachAndTheBodyGetsThere))]
    public void GivenLegsInAStartPosture_WhenTheGoalSitsOrStands_ThenTheFeetStepIntoReachAndTheBodyGetsThere(
        StartInput input)
    {
        // Given
        EchoRobot robot = new(s => s.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(input.Start)));

        // When
        robot.MoveTo(input.Goal);

        // Then
        robot.AssertStandsAt(
            input.Goal,
            input.Goal == Motion.Sitting ? WalkingParameters.Default.LowStanceWidth : input.Goal.StanceRadius);
        output.WriteLine($"Grounded feet slid at most {robot.FarthestSlide.Meters:F4} m.");
        Assert.True(robot.FarthestSlide <= LargestSlide, $"A grounded foot slid {robot.FarthestSlide.Meters:F4} m.");
    }

    [Fact]
    public void GivenStandingAtTheEdgeOfTheReachBudget_WhenTheGoalSits_ThenTheBodyStraightensAndSits()
    {
        // Given
        EchoRobot robot = new(s => MaydayTestObjectMother.StandAtFootprints(s, Motion.StandingStill));
        robot.MoveTo(Motion.StandingStill with
        {
            Lean = Motion.StandingStill.Lean with
            {
                Q = Q.FromAxisAngle(Vector3.Normalize(new Vector3(1, 1, 0)), ReachBudget.Measured.MaxRotation),
            },
        });

        // When
        robot.MoveTo(Motion.Sitting);

        // Then
        robot.AssertStandsAt(Motion.Sitting, WalkingParameters.Default.LowStanceWidth);
    }

    [Fact]
    public void GivenDefaultMap_WhenStandingAtTheLowWidthAtEveryHeightFromSittingToStanding_ThenEveryFootIsInItsHardRegion()
    {
        // Given
        var regions = MaydayTestObjectMother.DefaultLegRegions;
        var (sitting, standing) = (Motion.Sitting.Lean.Xyz.Z, Motion.StandingStill.Lean.Xyz.Z);
        var heights = Enumerable.Range(0, HeightSamples + 1)
            .Select(k => sitting + (standing - sitting) * k / HeightSamples);

        // When
        var outside = (
            from height in heights
            from legId in MaydayLegId.AllLegIds
            let footprint = Stance.GetFootprintInGroundFrameFor(legId, WalkingParameters.Default.LowStanceWidth)
            from offset in SeedOffsets
            let point = new Xyz(footprint.X, footprint.Y, -height) + offset
            where !regions.InHard(legId, point.ViewedFrom(legId))
            select $"{legId} at {height.Meters:F4} m, {offset} m off").ToList();

        // Then
        Assert.True(outside.Count == 0, "Outside the hard region: " + string.Join("; ", outside));
    }

    // Body heights sampled from sitting to standing: 0.0045 m apart, well within a region cell of 1/64 m.
    const int HeightSamples = 20;

    // Where the planner may seed a foot around its footprint: the posture map's lookup error in any direction.
    static readonly Xyz[] SeedOffsets =
    [
        Xyz.Zero,
        new(LargestSlide, Length.Zero, Length.Zero), new(-LargestSlide, Length.Zero, Length.Zero),
        new(Length.Zero, LargestSlide, Length.Zero), new(Length.Zero, -LargestSlide, Length.Zero),
        new(Length.Zero, Length.Zero, LargestSlide), new(Length.Zero, Length.Zero, -LargestSlide),
    ];

    // An echo Mayday whose planner is ticked by hand, following how far each grounded foot slides over the ground.
    sealed class EchoRobot
    {
        readonly RecordingMaydayStructure _structure;
        readonly WalkingGoalRenewer _renewer;
        readonly Dictionary<MaydayLegId, Xyz> _touchdowns = [];

        internal EchoRobot(Action<MaydayStructure> takeStartPose)
        {
            FakeTimeProvider clock = new();
            var echo = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
            takeStartPose(echo);
            _structure = new RecordingMaydayStructure(echo);
            Planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(_structure, clock);
            _renewer = new WalkingGoalRenewer(Planner, clock);
        }

        internal TrackingMaydayMotionPlanner Planner { get; }

        internal Length FarthestSlide { get; private set; } = Length.Zero;

        internal void MoveTo(Motion goal) => _renewer.WalkFor(goal, MoveTime, FollowGroundedFeet);

        internal void AssertStandsAt(Motion motion, Length stanceWidth)
        {
            var lean = AppliedLean();
            Assert.True((lean.Xyz - motion.Lean.Xyz).Length <= LeanTolerance, $"The body is at {lean.Xyz} m.");
            var expected = Stance.GetTipPositionsInThoraxFrameFor(motion with { StanceRadius = stanceWidth });
            foreach (var legId in MaydayLegId.AllLegIds)
                TestObjectFactory.AssertXyzEqual(
                    legId.ToString(), expected[legId], _structure.ReachedTips[^1][legId], LargestSlide);
            Assert.All(Legs().ToLegDict().Values, l => Assert.Equal(MaydayPlannerStatus.Phase.Grounded, l.Phase));
            Assert.All(Legs().ToLegDict().Values, l => Assert.False(l.OutsideHardRegion));
        }

        void FollowGroundedFeet()
        {
            foreach (var legId in MaydayLegId.AllLegIds)
            {
                // A foot still held in the air by a sitting robot does not slide over the ground.
                if (Legs()[legId].Phase != MaydayPlannerStatus.Phase.Grounded
                    || Legs()[legId].GroundPosition.Z > WalkingParameters.Default.SettleTolerance)
                {
                    _touchdowns.Remove(legId);
                    continue;
                }

                var tip = (AppliedLean() + Transform.FromXyz(_structure.ReachedTips[^1][legId])).Xyz;
                if (!_touchdowns.TryAdd(legId, tip))
                    FarthestSlide = UnitMath.Max(FarthestSlide, (tip - _touchdowns[legId] with { Z = tip.Z }).Length);
            }
        }

        Transform AppliedLean() =>
            Planner.Status.AppliedLean.IfNone(() => throw new InvalidOperationException("No applied lean."));

        MaydayStructureSet<MaydayPlannerStatus.LegStatus> Legs() =>
            Planner.Status.Legs.IfNone(() => throw new InvalidOperationException("No leg status."));
    }
}
