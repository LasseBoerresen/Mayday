using JetBrains.Annotations;
using LanguageExt;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Time;
using Xunit;
using static LanguageExt.Prelude;
using static Mayday.Domain.MotionPlanning.MaydayPlannerStatus;
using Length = UnitsNet.Length;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Walks the planner on echo joints with the robot's default posture map, tick by tick under a fake clock, and checks
/// the properties every walk must keep (MAY-121 design, Verification Plan): the grounded feet hold their shape and
/// stay where the joints put them, the centre of mass stays inside their support, no neighbours swing together, every
/// target lies in its leg's hard region, no joint turns too fast, the body keeps up with the commanded twist, the feet
/// settle home at zero twist, the planner turns idle after its goal is cleared and its feet are down, a goal that is
/// not renewed stops the body, no tick looks up too many postures, and the dead-reckoned pose follows the twist.
/// </summary>
/// <remarks>
/// The walks of <see cref="WalkingAtTheCapPropertyTests"/>, <see cref="SwayWalkingPropertyTests"/>,
/// <see cref="WidthWalkingPropertyTests"/>, <see cref="LowWalkingPropertyTests"/> and
/// <see cref="WalkingSequencePropertyTests"/> keep the same properties;
/// they are classes of their own so xUnit runs them in parallel.
/// </remarks>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class WalkingPropertyTests
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Tick = TrackingMaydayMotionPlanner.Tick;
    static readonly TimeSpan WalkDuration = TimeSpan.FromSeconds(60);

    [Fact]
    public void GivenWalkingRobot_WhenTheGoalIsNoLongerRenewed_ThenTheTwistIsZeroWithinTheTimeoutAndARampAndTheLeanIsKept()
    {
        // Given
        var walk = new EchoWalk();
        var lean = new Transform(
            Motion.StandingStill.Lean.Xyz + new Xyz(0, 0, 0.01), Q.FromRpy(new Rpy(0, 0, 0)));
        walk.Ticks.WalkFor(Motion.StandingStill with { Twist = EchoWalk.TwistOf(xCmPerS: 5), Lean = lean }, TimeSpan.FromSeconds(5));
        var lastRenewal = walk.Clock.GetUtcNow() - Tick;

        // When
        walk.Ticks.TickFor(TimeSpan.FromSeconds(2), walk.Observe);

        // Then
        // P12
        var stopped = lastRenewal + TimeSpan.FromSeconds(0.5) + Parameters.MinRampDuration + Tick;
        var afterStop = walk.Observations
            .Select((o, i) => (o, Time: lastRenewal + Tick * (i + 2)))
            .Where(t => t.Time >= stopped)
            .ToList();
        Assert.NotEmpty(afterStop);
        Assert.All(afterStop, t => Assert.Equal(0, t.o.Status.AchievedTwist.Xyz.X.MetersPerSecond));
        Assert.All(afterStop, t => Assert.True(t.o.Status.TimedOut, "The status does not report the timeout."));
        Assert.All(afterStop, t => Assert.Equal(Some(lean), t.o.Status.CommandedLean));
        walk.AssertEveryTickProperty("timed out");
    }

    [Fact]
    public void GivenStandingRobot_WhenWalkingForwardTenSeconds_ThenThePoseIsTheSummedAchievedTwist()
    {
        // Given
        var walk = new EchoWalk();

        // When
        walk.Ticks.WalkFor(Motion.StandingStill with { Twist = EchoWalk.TwistOf(xCmPerS: 5) }, TimeSpan.FromSeconds(10), walk.Observe);

        // Then
        // P14
        var summed = walk.Observations.Sum(o => o.Status.AchievedTwist.Xyz.X.MetersPerSecond * Tick.TotalSeconds);
        var pose = walk.Planner.Status.Pose;
        Assert.True(summed > 0, "The body did not move forward.");
        Assert.True(
            Math.Abs(pose.Xyz.X.Meters - summed) <= 0.01 * summed,
            $"Pose x {pose.Xyz.X.Centimeters:F3} cm, summed twist {summed * 100:F3} cm.");
        Assert.True(pose.Q.Angle.Revolutions < 1e-4, $"The pose yawed {pose.Q.Angle.Revolutions} rev.");
    }

    [Fact]
    public void GivenStandingRobot_WhenTheTwistChangesDirectionEverySecond_ThenEveryPropertyHoldsAndTheFeetSettleHome()
    {
        // Given
        var walk = new EchoWalk();
        Twist[] twists =
        [
            EchoWalk.TwistOf(xCmPerS: 5), EchoWalk.TwistOf(yCmPerS: 5), EchoWalk.TwistOf(xCmPerS: -5), EchoWalk.TwistOf(yawRevPerS: -0.03),
            EchoWalk.TwistOf(yCmPerS: -5), EchoWalk.TwistOf(xCmPerS: 3, yCmPerS: 4, yawRevPerS: 0.02),
        ];

        // When
        for (var second = 0; second < 30; second++)
            walk.Ticks.WalkFor(
                Motion.StandingStill with { Twist = twists[second % twists.Length] }, TimeSpan.FromSeconds(1), walk.Observe);
        walk.Ticks.WalkFor(Motion.StandingStill, EchoWalk.SettleDuration, walk.Observe);

        // Then
        walk.AssertEveryTickProperty("changing direction");
        walk.AssertFeetHome("changing direction", walk.Observations[^1]);
    }

    [Fact]
    public void GivenWalkingRobotWithALegInTheAir_WhenTheGoalIsCleared_ThenItLandsBeforeThePlannerTurnsIdle()
    {
        // Given
        var walk = new EchoWalk();
        var motion = Motion.StandingStill with { Twist = EchoWalk.TwistOf(xCmPerS: 5) };
        walk.Ticks.WalkFor(motion, TimeSpan.FromSeconds(2));
        while (!walk.Planner.Status.Legs.Exists(l => l.Any(s => s.Phase == Phase.Swinging)))
            walk.Ticks.WalkFor(motion, Tick);

        // When
        walk.Planner.Goal = Option<Timed<Motion>>.None;
        walk.Ticks.TickFor(TimeSpan.FromSeconds(3), walk.Observe);

        // Then
        var firstIdle = walk.Observations.FindIndex(o => o.Status.IsIdle);
        Assert.True(firstIdle > 0, "The planner turned idle at once, with a leg in the air.");
        var lean = walk.Observations[firstIdle - 1].Status.AppliedLean.IfNone(Transform.Zero);
        Assert.All(MaydayLegId.AllLegIds, l => Assert.True(
            Math.Abs((lean + Transform.FromXyz(walk.Observations[firstIdle].Tips[l])).Xyz.Z.Meters) <= EchoWalk.TipTolerance.Meters,
            $"{l}'s tip is off the ground when the planner turns idle."));
        walk.AssertEveryTickProperty("stopping", walk.Observations.Take(firstIdle).ToList());
    }

    [Fact]
    public void GivenWalkingRobot_WhenTheGoalLeansEveryTwoSeconds_ThenTheBodyLeansAndEveryPropertyHolds()
    {
        // Given
        var walk = new EchoWalk();
        var random = new Random(121);
        var period = TimeSpan.FromSeconds(2);

        // When
        for (var elapsed = TimeSpan.Zero; elapsed < WalkDuration; elapsed += period)
        {
            var motion = Motion.StandingStill with
            {
                Twist = EchoWalk.TwistOf(xCmPerS: 5), Lean = SwayStep.RandomTarget(random, ReachBudget.Measured),
            };
            walk.Ticks.WalkFor(motion, period, walk.Observe);
        }

        // Then
        walk.AssertEveryTickProperty("leaning while walking");
        var farthest = walk.Observations.Max(o =>
            (o.Status.AppliedLean.IfNone(Transform.Zero).Xyz - Motion.StandingStill.Lean.Xyz).Length.Centimeters);
        Assert.True(farthest > 1, $"The body shifted at most {farthest:F2} cm while walking.");
    }
}
