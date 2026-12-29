using JetBrains.Annotations;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Time;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Sways the planner on echo joints from sway's stand-up, tick by tick under a fake clock, and checks that it keeps the
/// properties of every walk (<see cref="EchoWalk"/>) and stays near where it started.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class SwayWalkingPropertyTests(ITestOutputHelper output)
{
    static readonly TimeSpan WalkDuration = TimeSpan.FromSeconds(60);

    // Sway with twist and width: long enough for its pose to drift, were it to.
    static readonly TimeSpan SwayDuration = TimeSpan.FromMinutes(3);

    // Sway steps when it runs: a lift or more per leg per minute, at the least.
    const int LeastSwayLifts = 18;

    // But slightly: about one step per leg per 5 s sway target, at most 13 lifts per leg per minute. At the 0.215 m
    // stance (MAY-167) each foot has about half the room to step it had at 0.2675 m, so its steps are shorter: the
    // sway made 201 lifts at 0.2675 m and 218 at 0.215 m.
    const int MostSwayLifts = 6 * 13 * 3;

    // Sway turns the body, at a fifth of its turn cap at least.
    static readonly RotationalSpeed LeastSwayTurnRate = SwayStep.MaxTurnRate / 5;

    [Fact]
    public void GivenSwaysWakeUp_WhenSwayingAMinuteAtZeroTwist_ThenTheBodyLeansAndEveryPropertyHolds()
    {
        // Given
        // Sway's stand-up: sitting, every tip in the air over its footprint, then the planner raises the body.
        var walk = new EchoWalk(standingUp: true);
        var risen = walk.Observations.Count;
        var random = new Random(121);
        var swayPeriod = TimeSpan.FromSeconds(2);

        // When
        for (var elapsed = TimeSpan.Zero; elapsed < WalkDuration; elapsed += swayPeriod)
        {
            walk.Planner.Goal = walk.Clock.ScheduleIn(
                Motion.StandingStill with { Lean = SwayStep.RandomTarget(random, ReachBudget.Measured) },
                swayPeriod);
            walk.Ticks.TickFor(swayPeriod, walk.Observe);
        }

        // Then
        walk.AssertEveryTickProperty("sway");
        walk.AssertFeetHome("sway", walk.Observations[^1]);
        // From the standing lean the stand-up ends at, so the rise itself does not count as swaying.
        var farthest = walk.Observations.Skip(risen).Max(o =>
            (o.Status.AppliedLean.IfNone(Transform.Zero).Xyz - Motion.StandingStill.Lean.Xyz).Length);
        Assert.True(
            farthest > Length.FromMeters(0.01), $"The body shifted at most {farthest.Meters:F4} m while swaying.");
    }

    [Fact]
    public void GivenSwaysWakeUp_WhenSwayingThreeMinutesWithTwistAndWidth_ThenItStepsEveryPropertyHoldsAndThePoseStaysNear()
    {
        // Given
        // Sway's stand-up, then sway's goals, renewed as often as sway renews them.
        var walk = new EchoWalk(standingUp: true);
        var risen = walk.Observations.Count;
        var goals = new SwayGoals(new Random(166), ReachBudget.Measured);
        List<Length> widths = [];

        // When
        for (var elapsed = TimeSpan.Zero; elapsed < SwayDuration; elapsed += SwayGoals.RenewalInterval)
        {
            var next = goals.Next(walk.Clock.GetUtcNow(), walk.Planner.Status.Pose);
            walk.Planner.Goal = next.Goal;
            widths.Add(next.Target.StanceRadius);
            walk.Ticks.TickFor(SwayGoals.RenewalInterval, walk.Observe);
        }

        var swayed = walk.Observations.Count;
        walk.Ticks.WalkFor(Motion.StandingStill, EchoWalk.SettleDuration, walk.Observe);

        // Then
        output.WriteLine(walk.Summary("sway with twist and width", swayed));
        walk.AssertEveryTickProperty("sway with twist and width");
        walk.AssertFeetHome("sway with twist and width", walk.Observations[^1]);
        var poses = walk.Observations.Take(swayed).Select(o => o.Status.Pose).ToList();
        var farthestShift = poses.Select(ShiftOf).Max();
        var farthestTurn = poses.Select(p => p.Q.Angle).Max();
        var fastestTurn = walk.Observations.Take(swayed).Select(o => o.Status.AchievedTwist.Rpy.Y.Abs()).Max();
        output.WriteLine(
            $"Farthest from the start: {farthestShift.Centimeters:F2} cm, {farthestTurn.Revolutions:F4} rev; "
            + $"widths {widths.Min().Centimeters:F2} to {widths.Max().Centimeters:F2} cm.");
        Assert.True(
            farthestShift <= SwayStep.MaxBodyShift,
            $"The body drifted {farthestShift.Centimeters:F2} cm from where the sway started.");
        Assert.True(
            farthestTurn <= SwayStep.MaxBodyTurn,
            $"The body turned {farthestTurn.Revolutions:F4} rev from where the sway started.");
        Assert.All(walk.Observations.Take(swayed), o => Assert.False(o.Status.TimedOut, "A sway goal timed out."));
        Assert.True(fastestTurn > LeastSwayTurnRate, "The body never turned.");
        // From the default footprints the stand-up ends at, so its steps in from the rise width do not count.
        var lifts = walk.Lifts(walk.Observations.Take(swayed).Skip(risen).ToList());
        Assert.True(lifts >= LeastSwayLifts, $"Only {lifts} lifts while swaying.");
        Assert.True(lifts <= MostSwayLifts, $"{lifts} lifts while swaying, more than {MostSwayLifts}.");
    }

    static Length ShiftOf(Transform pose) =>
        Length.FromMeters(Math.Sqrt(Math.Pow(pose.Xyz.X.Meters, 2) + Math.Pow(pose.Xyz.Y.Meters, 2)));
}
