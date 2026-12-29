using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using Xunit;
using Xunit.Abstractions;
using static LanguageExt.Prelude;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Changes the stance width of the planner on echo joints, standing and walking, tick by tick under a fake clock, and
/// checks that it keeps the properties of every walk (<see cref="EchoWalk"/>) and steps to the new footprints.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class WidthWalkingPropertyTests(ITestOutputHelper output)
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;

    [Fact]
    public void GivenStandingRobot_WhenTheWidthChangesToEachEndOfTheRange_ThenTheFeetStepToItsFootprintsAndEveryPropertyHolds()
    {
        // Given
        var walk = new EchoWalk();
        var (least, greatest) = Parameters.StanceWidthRange;

        // When
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = greatest }, EchoWalk.SettleDuration, walk.Observe);
        var widened = walk.Observations[^1];
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = least }, EchoWalk.SettleDuration, walk.Observe);
        var narrowed = walk.Observations[^1];

        // Then
        walk.AssertEveryTickProperty("changing width standing");
        walk.AssertFeetHome("widened", widened, greatest);
        walk.AssertFeetHome("narrowed", narrowed, least);
        Assert.All(walk.Observations, o => Assert.False(o.Status.WidthClamped, "A width inside the range was clamped."));
    }

    [Fact]
    public void GivenWalkingRobot_WhenTheWidthChangesMidWalk_ThenEveryPropertyHoldsAndTheFeetSettleOnTheNewFootprints()
    {
        // Given
        var walk = new EchoWalk();
        var (least, greatest) = Parameters.StanceWidthRange;
        var forward = Motion.StandingStill with { Twist = EchoWalk.TwistOf(xCmPerS: 5) };
        walk.Ticks.WalkFor(forward, TimeSpan.FromSeconds(5), walk.Observe);

        // When
        walk.Ticks.WalkFor(forward with { StanceRadius = least }, TimeSpan.FromSeconds(10), walk.Observe);
        walk.Ticks.WalkFor(forward with { StanceRadius = greatest }, TimeSpan.FromSeconds(10), walk.Observe);
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = greatest }, EchoWalk.SettleDuration, walk.Observe);

        // Then
        output.WriteLine(walk.Summary("changing width walking", walk.Observations.Count));
        walk.AssertEveryTickProperty("changing width walking");
        walk.AssertFeetHome("changing width walking", walk.Observations[^1], greatest);
    }

    [Fact]
    public void GivenStandingRobot_WhenTheGoalsWidthIsOutsideTheRange_ThenItIsClampedReportedAndTheFeetStepToTheNearestEnd()
    {
        // Given
        var walk = new EchoWalk();
        var tooWide = Parameters.StanceWidthRange.Max * 1.5;

        // When
        walk.Ticks.WalkFor(Motion.StandingStill with { StanceRadius = tooWide }, EchoWalk.SettleDuration, walk.Observe);

        // Then
        Assert.All(walk.Observations, o =>
        {
            Assert.True(o.Status.WidthClamped, "The status does not report the clamp.");
            Assert.Equal(Some(tooWide), o.Status.CommandedStanceWidth);
            Assert.Equal(Some(Parameters.StanceWidthRange.Max), o.Status.AppliedStanceWidth);
        });
        walk.AssertEveryTickProperty("too wide");
        walk.AssertFeetHome("too wide", walk.Observations[^1], Parameters.StanceWidthRange.Max);
    }
}
