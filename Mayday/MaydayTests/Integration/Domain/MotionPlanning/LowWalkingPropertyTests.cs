using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Walks the planner on echo joints with the body so low that, at the default stance width, a foot can drift to where it
/// has no room to lift, which stops the body for good.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class LowWalkingPropertyTests(ITestOutputHelper output)
{
    static readonly TimeSpan Tick = TrackingMaydayMotionPlanner.Tick;

    [Theory]
    [InlineData(0.09, 5, 0, 0)]
    [InlineData(0.09, 0, 5, 0)]
    [InlineData(0.09, 3, 0, 0.02)]
    [InlineData(0.09, 3, 0, -0.02)]
    [InlineData(0.1, 5, 0, 0)]
    [InlineData(0.1, 0, 5, 0)]
    [InlineData(0.1, 3, 0, 0.02)]
    [InlineData(0.1, 3, 0, -0.02)]
    public void GivenStandingLowAtTheDefaultWidth_WhenWalking_ThenTheBodyKeepsUpAndEveryPropertyHolds(
        double heightMeters, double xCmPerS, double yCmPerS, double yawRevPerS)
    {
        // Given
        var id = $"{heightMeters} m, {xCmPerS}, {yCmPerS} cm/s, {yawRevPerS} rev/s";
        var walk = new EchoWalk();
        var low = Motion.StandingStill with { Lean = Transform.FromXyz(new Xyz(0, 0, heightMeters)) };
        walk.Ticks.WalkFor(low, TimeSpan.FromSeconds(3), walk.Observe);
        var stood = walk.Observations.Count;
        var twist = EchoWalk.TwistOf(xCmPerS: xCmPerS, yCmPerS: yCmPerS, yawRevPerS: yawRevPerS);

        // When
        walk.Ticks.WalkFor(low with { Twist = twist }, TimeSpan.FromSeconds(20), walk.Observe);

        // Then
        output.WriteLine(walk.Summary(id, walk.Observations.Count));
        walk.AssertEveryTickProperty(id);
        var steppedOut = stood + (int)(TimeSpan.FromSeconds(5) / Tick);
        walk.AssertTheBodyKeepsUp(id, twist, walk.Observations.Skip(steppedOut).ToList());
    }
}
