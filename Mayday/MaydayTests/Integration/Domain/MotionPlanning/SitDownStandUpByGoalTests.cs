using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain;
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

    static readonly Motion Sitting = Motion.StandingStill with
    {
        Lean = Transform.FromXyz(new Xyz(0, 0, 0.03)),
    };

    // Lets the lean go anywhere between sitting and standing.
    static readonly ReachBudget Budget = new(
        Angle.FromRevolutions(0.025), Length.FromMeters(0.1), Motion.StandingStill.Lean.Xyz);

    [Fact]
    public void GivenStandingAtTheDefaultWidth_WhenTheGoalSitsAndThenStands_ThenTheFeetStepOutAndHomeAndNoGroundedFootSlides()
    {
        // Given
        EchoRobot robot = new(s => MaydayTestObjectMother.StandAtFootprints(s, Motion.StandingStill));

        // When
        robot.MoveTo(Sitting);

        // Then
        robot.AssertStandsAt(Sitting, WalkingParameters.Default.LowStanceWidth);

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
        robot.MoveTo(Sitting);

        // When
        robot.MoveTo(Sitting with { Twist = EchoWalk.TwistOf(xCmPerS: 3) });

        // Then
        Assert.True(robot.Planner.Status.TwistClamped);
        Assert.Equal(Length.Zero, robot.Planner.Status.Pose.Xyz.Length);
        robot.AssertStandsAt(Sitting, WalkingParameters.Default.LowStanceWidth);
    }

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
            Planner = MaydayTestObjectMother.CreatePlannerWithDefaultMap(_structure, clock, Budget);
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
                if (Legs()[legId].Phase != MaydayPlannerStatus.Phase.Grounded)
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
