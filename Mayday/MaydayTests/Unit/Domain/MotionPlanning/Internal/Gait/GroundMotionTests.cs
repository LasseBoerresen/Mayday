using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(GroundMotion))]
public class GroundMotionTests
{
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(50);

    static Twist TwistOf(double vxCmPerS, double vyCmPerS, double yawRevPerS) =>
        new(
            new XyzSpeed(Speed.FromCentimetersPerSecond(vxCmPerS), Speed.FromCentimetersPerSecond(vyCmPerS), Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(yawRevPerS)));

    static double DistanceMeters(Xyz a, Xyz b) =>
        Math.Sqrt(Math.Pow((a.X - b.X).Meters, 2) + Math.Pow((a.Y - b.Y).Meters, 2) + Math.Pow((a.Z - b.Z).Meters, 2));

    // Six points like a hexapod's feet, on the ground.
    static readonly Xyz[] Feet =
    [
        new(0.17, 0.16, 0), new(0, 0.225, 0), new(-0.17, 0.16, 0),
        new(-0.17, -0.16, 0), new(0, -0.225, 0), new(0.17, -0.16, 0),
    ];

    [Fact]
    public void GivenPureTurn_WhenMoved_ThenKeepsTheDistanceFromTheOriginAndTurnsTheOtherWay()
    {
        // Given
        var point = new Xyz(0.2, 0.1, 0);
        var twist = TwistOf(0, 0, 0.05);

        // When
        var moved = GroundMotion.Moved(point, twist, TimeSpan.FromSeconds(1));

        // Then
        Assert.Equal(DistanceMeters(point, Xyz.Zero), DistanceMeters(moved, Xyz.Zero), 1e-12);
        var turnedRevolutions =
            (Math.Atan2(moved.Y.Meters, moved.X.Meters) - Math.Atan2(point.Y.Meters, point.X.Meters)) / (2 * Math.PI);
        Assert.Equal(-0.05, turnedRevolutions, 1e-12);
    }

    [Fact]
    public void GivenZeroYaw_WhenMoved_ThenMovesStraightBackAgainstTheTwist()
    {
        // Given
        var point = new Xyz(0.2, 0.1, -0.01);
        var twist = TwistOf(5, 2, 0);

        // When
        var moved = GroundMotion.Moved(point, twist, TimeSpan.FromSeconds(1));

        // Then
        Assert.True(moved.IsAlmostEqual(new Xyz(0.15, 0.08, -0.01), Length.FromNanometers(1)), $"Moved to {moved}.");
    }

    [Fact]
    public void GivenTwist_WhenMovedOnceForOneSecond_ThenEqualsTwentyMovesOf50Ms()
    {
        // Given
        var point = new Xyz(0.17, -0.16, 0);
        var twist = TwistOf(4, -1.5, 0.03);

        // When
        var once = GroundMotion.Moved(point, twist, TimeSpan.FromSeconds(1));
        var inTicks = Enumerable.Range(0, 20).Aggregate(point, (p, _) => GroundMotion.Moved(p, twist, Tick));

        // Then
        Assert.Equal(0, DistanceMeters(once, inTicks), 1e-12);
    }

    [Fact]
    public void GivenSixFeet_WhenMoved1200Ticks_ThenTheirDistancesStayWithin1Micrometre()
    {
        // Given
        var twist = TwistOf(5, 1, 0.03);
        var before = Feet.SelectMany(a => Feet.Select(b => DistanceMeters(a, b))).ToList();

        // When
        var feet = Feet;
        for (var i = 0; i < 1200; i++)
            feet = feet.Select(f => GroundMotion.Moved(f, twist, Tick)).ToArray();

        // Then
        var after = feet.SelectMany(a => feet.Select(b => DistanceMeters(a, b))).ToList();
        Assert.All(before.Zip(after), pair => Assert.Equal(pair.First, pair.Second, 1e-6));
    }

    public record DriftInput(TestId Id, Xyz Point, Twist Twist, double DriftXExpectedCmPerS, double DriftYExpectedCmPerS)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<DriftInput> DataFor_GivenPointAndTwist_WhenDrift_ThenIsMinusVxMinusOmegaYAndVyPlusOmegaX() =>
    [
        new(Id: "walking forward", Point: new Xyz(0.2, 0.1, 0), Twist: TwistOf(5, 0, 0),
            DriftXExpectedCmPerS: -5, DriftYExpectedCmPerS: 0),
        new(Id: "turning left, a point ahead", Point: new Xyz(0.2, 0, 0), Twist: TwistOf(0, 0, 1 / (2 * Math.PI)),
            DriftXExpectedCmPerS: 0, DriftYExpectedCmPerS: -20),
        new(Id: "turning left, a point on the left", Point: new Xyz(0, 0.2, 0), Twist: TwistOf(0, 0, 1 / (2 * Math.PI)),
            DriftXExpectedCmPerS: 20, DriftYExpectedCmPerS: 0),
        new(Id: "on the centre of rotation", Point: new Xyz(-0.1, 0.2, 0), Twist: TwistOf(20, 10, 1 / (2 * Math.PI)),
            DriftXExpectedCmPerS: 0, DriftYExpectedCmPerS: 0),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenPointAndTwist_WhenDrift_ThenIsMinusVxMinusOmegaYAndVyPlusOmegaX))]
    public void GivenPointAndTwist_WhenDrift_ThenIsMinusVxMinusOmegaYAndVyPlusOmegaX(DriftInput input)
    {
        // Given
        var (point, twist) = (input.Point, input.Twist);

        // When
        var drift = GroundMotion.Drift(point, twist);

        // Then
        Assert.Equal(input.DriftXExpectedCmPerS, drift.X.CentimetersPerSecond, 1e-9);
        Assert.Equal(input.DriftYExpectedCmPerS, drift.Y.CentimetersPerSecond, 1e-9);
        Assert.Equal(
            Math.Sqrt(Math.Pow(input.DriftXExpectedCmPerS, 2) + Math.Pow(input.DriftYExpectedCmPerS, 2)),
            GroundMotion.DriftSpeed(point, twist).CentimetersPerSecond,
            1e-9);
    }

    [Fact]
    public void GivenTurningTwist_WhenCentreOfRotation_ThenIsTheOnePointThatDoesNotDrift()
    {
        // Given
        var twist = TwistOf(20, 10, 1 / (2 * Math.PI));

        // When
        var centre = GroundMotion.CentreOfRotation(twist);

        // Then
        var point = centre.IfNone(() => throw new Xunit.Sdk.XunitException("No centre."));
        Assert.True(point.IsAlmostEqual(new Xyz(-0.1, 0.2, 0), Length.FromNanometers(1)), $"Centre at {point}.");
        Assert.True(GroundMotion.CentreOfRotation(TwistOf(5, 0, 0)).IsNone);
    }

    [Fact]
    public void GivenStraightTwist_WhenMarch_ThenStepsAlongTheDriftEveryStep()
    {
        // Given
        var start = new Xyz(0.17, 0.16, 0);
        var twist = TwistOf(3, 4, 0);

        // When
        var points = GroundMotion.March(start, twist, Length.FromCentimeters(0.5)).Take(4).ToList();

        // Then
        Assert.True(points[0].IsAlmostEqual(new Xyz(0.167, 0.156, 0), Length.FromNanometers(1)), $"First at {points[0]}.");
        Assert.True(points[3].IsAlmostEqual(new Xyz(0.158, 0.144, 0), Length.FromNanometers(1)), $"Fourth at {points[3]}.");
    }

    [Fact]
    public void GivenTurn_WhenMarch_ThenStaysOnItsCircleAtEqualSteps()
    {
        // Given
        var start = new Xyz(0, 0.225, 0);
        var twist = TwistOf(0, 0, 0.02);

        // When
        var points = GroundMotion.March(start, twist, Length.FromCentimeters(0.5)).Take(50).ToList();

        // Then
        Assert.All(points, p => Assert.Equal(0.225, DistanceMeters(p, Xyz.Zero), 1e-12));
        var arc = 0.005 / 0.225;
        Assert.Equal(2 * 0.225 * Math.Sin(arc / 2), DistanceMeters(start, points[0]), 1e-12);
    }

    [Fact]
    public void GivenNoDrift_WhenMarch_ThenIsEmpty()
    {
        // Given
        var start = new Xyz(0.1, 0.1, 0);

        // When
        var points = GroundMotion.March(start, Twist.Zero, Length.FromCentimeters(0.5));

        // Then
        Assert.Empty(points);
    }

    [Fact]
    public void GivenTwist_WhenReversed_ThenMovingForwardThenReversedReturnsToTheStart()
    {
        // Given
        var start = new Xyz(0.17, -0.16, 0);
        var twist = TwistOf(4, -1.5, 0.03);

        // When
        var there = GroundMotion.Moved(start, twist, TimeSpan.FromSeconds(1));
        var back = GroundMotion.Moved(there, GroundMotion.Reversed(twist), TimeSpan.FromSeconds(1));

        // Then
        Assert.Equal(0, DistanceMeters(start, back), 1e-12);
    }
}
