using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Walks the planner on echo joints at the fastest twist, <see cref="WalkingParameters.MaxSpeed"/> and
/// <see cref="WalkingParameters.MaxTurnRate"/>: at a wide stance the body keeps up with it, and at the default stance,
/// where the legs have less room to step and it may lag, every walk stays as safe.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class FastWalkingPropertyTests(ITestOutputHelper output)
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan WalkDuration = TimeSpan.FromSeconds(30);
    static readonly Length WideStance = Length.FromMeters(0.25);

    public record WalkInput(TestId Id, double X, double Y, double Yaw)
    {
        // These shares of the fastest walk and turn.
        public Twist Twist => new(
            new XyzSpeed(Parameters.MaxSpeed * X, Parameters.MaxSpeed * Y, Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, Parameters.MaxTurnRate * Yaw));

        public override string ToString() => Id;
    }

    public static TheoryData<WalkInput> DataFor_GivenWideStance_WhenWalkingAtTheCap_ThenTheBodyKeepsUpStopsAndEveryPropertyHolds() =>
    [
        new("forward", X: 1, Y: 0, Yaw: 0),
        new("backward", -1, 0, 0),
        new("sideways", 0, 1, 0),
        new("turn in place", 0, 0, 1),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenWideStance_WhenWalkingAtTheCap_ThenTheBodyKeepsUpStopsAndEveryPropertyHolds))]
    public void GivenWideStance_WhenWalkingAtTheCap_ThenTheBodyKeepsUpStopsAndEveryPropertyHolds(WalkInput input)
    {
        // Given
        var walk = new EchoWalk();
        var wide = Motion.StandingStill with { StanceRadius = WideStance };
        walk.Ticks.WalkFor(wide, EchoWalk.SettleDuration, walk.Observe);
        var stood = walk.Observations.Count;

        // When
        walk.Ticks.WalkFor(wide with { Twist = input.Twist }, WalkDuration, walk.Observe);
        var walked = walk.Observations.Count;
        walk.Ticks.WalkFor(wide, EchoWalk.SettleDuration, walk.Observe);

        // Then
        output.WriteLine(walk.Summary(input.Id, walked));
        walk.AssertEveryTickProperty(input.Id);
        walk.AssertTheBodyKeepsUp(input.Id, input.Twist, walk.Observations.Take(walked).Skip(stood).ToList());
        walk.AssertFeetHome(input.Id, walk.Observations[^1], WideStance);
    }

    public static TheoryData<WalkInput> DataFor_GivenDefaultStance_WhenWalkingAtTheCap_ThenEveryPropertyHoldsAndTheBodyMovesOn() =>
    [
        new("forward", X: 1, Y: 0, Yaw: 0),
        new("sideways", 0, 1, 0),
        new("turn in place", 0, 0, 1),
        new("forward turning", 1, 0, 1),
        new("diagonal turning", 0.7, -0.7, 0.7),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenDefaultStance_WhenWalkingAtTheCap_ThenEveryPropertyHoldsAndTheBodyMovesOn))]
    public void GivenDefaultStance_WhenWalkingAtTheCap_ThenEveryPropertyHoldsAndTheBodyMovesOn(WalkInput input)
    {
        // Given
        var walk = new EchoWalk();

        // When
        walk.Ticks.WalkFor(Motion.StandingStill with { Twist = input.Twist }, WalkDuration, walk.Observe);

        // Then
        output.WriteLine(walk.Summary(input.Id, walk.Observations.Count));
        walk.AssertEveryTickProperty(input.Id);
        // On average over the walk, at least a quarter of the twist: it never stops for good.
        var share = walk.Observations.Average(o => ShareOf(o.Status.AchievedTwist, input.Twist));
        output.WriteLine($"{input.Id}: {share:P0} of the twist.");
        Assert.True(share >= 0.25, $"{input.Id}: walked {share:P0} of the twist.");
    }

    // The body keeps the twist's direction, so one axis that moves tells the share of all.
    static double ShareOf(Twist achieved, Twist commanded) =>
        commanded.Xyz.X.MetersPerSecond != 0 ? achieved.Xyz.X / commanded.Xyz.X
        : commanded.Xyz.Y.MetersPerSecond != 0 ? achieved.Xyz.Y / commanded.Xyz.Y
        : achieved.Rpy.Y / commanded.Rpy.Y;
}
