using JetBrains.Annotations;
using LanguageExt;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using static Mayday.Domain.MotionPlanning.MaydayPlannerStatus;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Walks the planner on echo joints for a minute in each direction at 0.05 m/s or 0.03 rev/s, which the body keeps up with at
/// the default stance, tick by tick under a fake clock, and checks that it keeps the properties of every walk (<see cref="EchoWalk"/>), keeps up with the twist and
/// settles home.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class WalkingAtTheCapPropertyTests(ITestOutputHelper output)
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Tick = TrackingMaydayMotionPlanner.Tick;
    static readonly TimeSpan WalkDuration = TimeSpan.FromSeconds(60);

    public static TheoryData<WalkInput> DataFor_GivenStandingRobot_WhenWalkingAMinuteAtTheCap_ThenEveryPropertyHolds() =>
        new()
        {
            new(Id: "forward", Twist: EchoWalk.TwistOf(xCmPerS: 5)),
            new(Id: "backward", Twist: EchoWalk.TwistOf(xCmPerS: -5)),
            new(Id: "sideways", Twist: EchoWalk.TwistOf(yCmPerS: 5)),
            new(Id: "turn in place", Twist: EchoWalk.TwistOf(yawRevPerS: 0.03)),
            new(Id: "mix", Twist: EchoWalk.TwistOf(xCmPerS: 3, yCmPerS: -2, yawRevPerS: 0.02)),
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenStandingRobot_WhenWalkingAMinuteAtTheCap_ThenEveryPropertyHolds))]
    public void GivenStandingRobot_WhenWalkingAMinuteAtTheCap_ThenEveryPropertyHolds(WalkInput input)
    {
        // Given
        var walk = new EchoWalk();
        var motion = Motion.StandingStill with { Twist = input.Twist };

        // When
        walk.Ticks.WalkFor(motion, WalkDuration, walk.Observe);
        var walked = walk.Observations.Count;
        walk.Ticks.WalkFor(Motion.StandingStill, EchoWalk.SettleDuration, walk.Observe);
        walk.Planner.Goal = Option<Timed<Motion>>.None;
        walk.Ticks.TickFor(TimeSpan.FromSeconds(1), walk.Observe);

        // Then
        output.WriteLine(walk.Summary(input.Id, walked));
        walk.AssertEveryTickProperty(input.Id);
        walk.AssertNoLegLiftsWithinOneSwingOfLanding(input.Id, walk.Observations.Take(walked).ToList());
        walk.AssertTheBodyKeepsUp(input.Id, Capped(input.Twist), walk.Observations.Take(walked).ToList());
        walk.AssertFeetHome(input.Id, walk.Observations[walk.Observations.Count - 1 - (int)(1 / Tick.TotalSeconds)]);
        Assert.True(walk.Planner.Status.IsIdle, $"{input.Id}: not idle 1 s after the goal was cleared.");
        Assert.True(
            walk.Observations.Take(walked).Any(o => o.Status.Legs.Exists(l => l.Any(s => s.Phase == Phase.Swinging))),
            $"{input.Id}: no leg ever lifted.");
    }

    public record WalkInput(TestId Id, Twist Twist)
    {
        public override string ToString() => Id;
    }

    // The twist the walking core walks toward: scaled down as a whole to the fastest walk and turn.
    static Twist Capped(Twist twist)
    {
        var speed = Math.Sqrt(Math.Pow(twist.Xyz.X.MetersPerSecond, 2) + Math.Pow(twist.Xyz.Y.MetersPerSecond, 2));
        var turn = Math.Abs(twist.Rpy.Y.RadiansPerSecond);
        var scale = Math.Min(
            1,
            Math.Min(
                speed > 0 ? Parameters.MaxSpeed.MetersPerSecond / speed : 1,
                turn > 0 ? Parameters.MaxTurnRate.RadiansPerSecond / turn : 1));
        return new Twist(
            new XyzSpeed(twist.Xyz.X * scale, twist.Xyz.Y * scale, Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, twist.Rpy.Y * scale));
    }
}
