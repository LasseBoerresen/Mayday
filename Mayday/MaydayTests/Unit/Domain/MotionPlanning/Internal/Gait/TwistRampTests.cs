using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(TwistRamp))]
public class TwistRampTests
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(50);

    static Twist Forward(double centimetersPerSecond) =>
        new(new XyzSpeed(Speed.FromCentimetersPerSecond(centimetersPerSecond), Speed.Zero, Speed.Zero), RpySpeed.Zero);

    static Twist Turning(double revolutionsPerSecond) =>
        new(
            XyzSpeed.Zero,
            new RpySpeed(
                RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(revolutionsPerSecond)));

    // The ramp after ticking toward the target until its plan has ended.
    static TwistRamp SettledAt(Twist target)
    {
        var ramp = TwistRamp.AtRest;
        for (var i = 0; i < 40; i++)
            ramp = ramp.Next(target, Tick, Parameters);
        return ramp;
    }

    public record DurationInput(TestId Id, Twist Target, double DurationExpectedSeconds)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<DurationInput>
        DataFor_GivenRestingRamp_WhenTargetSet_ThenPlanTakesTheLongestOfTheFloorAndEachAxis() =>
    [
        new(Id: "small change: the 0.3 s floor", Target: Forward(1), DurationExpectedSeconds: 0.3),
        new(Id: "5 cm/s at 20 cm/s²: still the floor", Target: Forward(5), DurationExpectedSeconds: 0.3),
        new(Id: "10 cm/s at 20 cm/s²", Target: Forward(10), DurationExpectedSeconds: 0.5),
        new(Id: "0.1 rev/s at 0.2 rev/s²", Target: Turning(0.1), DurationExpectedSeconds: 0.5),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenRestingRamp_WhenTargetSet_ThenPlanTakesTheLongestOfTheFloorAndEachAxis))]
    public void GivenRestingRamp_WhenTargetSet_ThenPlanTakesTheLongestOfTheFloorAndEachAxis(DurationInput input)
    {
        // Given
        var rest = TwistRamp.AtRest;

        // When
        var ramp = rest.Next(input.Target, TimeSpan.Zero, Parameters);

        // Then
        Assert.Equal(input.DurationExpectedSeconds, ramp.Duration.TotalSeconds, 1e-9);
        Assert.Equal(input.Target.Xyz.X.MetersPerSecond, ramp.Target.Xyz.X.MetersPerSecond, 1e-12);
        Assert.Equal(input.Target.Rpy.Y.RadiansPerSecond, ramp.Target.Rpy.Y.RadiansPerSecond, 1e-12);
    }

    [Fact]
    public void GivenFixedTarget_WhenTickedPastTheDuration_ThenIsExactlyTheTargetWithZeroAcceleration()
    {
        // Given
        var target = new Twist(
            new XyzSpeed(Speed.FromCentimetersPerSecond(4), Speed.FromCentimetersPerSecond(-2), Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(0.03)));

        // When
        var ramp = SettledAt(target);

        // Then
        Assert.Equal(target.Xyz.X.MetersPerSecond, ramp.Twist.Xyz.X.MetersPerSecond);
        Assert.Equal(target.Xyz.Y.MetersPerSecond, ramp.Twist.Xyz.Y.MetersPerSecond);
        Assert.Equal(target.Rpy.Y.RadiansPerSecond, ramp.Twist.Rpy.Y.RadiansPerSecond);
        Assert.Equal(
            (0.0, 0.0, 0.0),
            (ramp.Acceleration.X.MetersPerSecondSquared, ramp.Acceleration.Y.MetersPerSecondSquared,
                ramp.Acceleration.Yaw.RadiansPerSecondSquared));
        Assert.Equal(ramp.Duration, ramp.Elapsed);
    }

    [Fact]
    public void GivenWalkingAt5CmPerSecond_WhenTargetIsZero_ThenIsAtRestWithinTheRampPlusOneTick()
    {
        // Given
        var ramp = SettledAt(Forward(5));

        // When
        var elapsed = TimeSpan.Zero;
        while (!ramp.IsAtRest && elapsed < TimeSpan.FromSeconds(2))
        {
            ramp = ramp.Next(Twist.Zero, Tick, Parameters);
            elapsed += Tick;
        }

        // Then
        Assert.True(ramp.IsAtRest);
        Assert.True(elapsed <= TimeSpan.FromSeconds(0.3) + Tick, $"At rest after {elapsed.TotalSeconds} s.");
        Assert.Equal(0.0, ramp.Twist.Xyz.X.MetersPerSecond);
    }

    [Fact]
    public void GivenRestingRamp_WhenRampingToATarget_ThenNeverPassesIt()
    {
        // Given
        var ramp = TwistRamp.AtRest;

        // When
        var speeds = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            ramp = ramp.Next(Forward(10), Tick / 5, Parameters);
            speeds.Add(ramp.Twist.Xyz.X.CentimetersPerSecond);
        }

        // Then
        Assert.All(speeds, speed => Assert.InRange(speed, 0, 10));
        Assert.Equal(speeds.Order(), speeds);
    }

    [Fact]
    public void GivenRampMidway_WhenTargetChanges_ThenTwistAccelerationAndJerkAreContinuous()
    {
        // Given
        var ramp = TwistRamp.AtRest.Next(Forward(5), Tick, Parameters).Next(Forward(5), Tick, Parameters);

        // When
        var retargeted = ramp.Next(Forward(-3), TimeSpan.Zero, Parameters);

        // Then
        Assert.True(ramp.Acceleration.X.MetersPerSecondSquared > 0, "The ramp should be accelerating midway.");
        Assert.Equal(ramp.Twist.Xyz.X.MetersPerSecond, retargeted.Twist.Xyz.X.MetersPerSecond, 1e-12);
        Assert.Equal(
            ramp.Acceleration.X.MetersPerSecondSquared, retargeted.Acceleration.X.MetersPerSecondSquared, 1e-12);
        Assert.Equal(-0.03, retargeted.Target.Xyz.X.MetersPerSecond, 1e-12);
        // Jerk, as the change of acceleration over a short step: the same on the old and the new plan. Dropping the
        // jerk when re-planning would change it by about 3 m/s³.
        var jerkBefore = JerkX(ramp, Forward(5));
        var jerkAfter = JerkX(retargeted, Forward(-3));
        Assert.True(Math.Abs(jerkBefore) > 1, $"The ramp should have a jerk midway, has {jerkBefore} m/s³.");
        Assert.Equal(jerkBefore, jerkAfter, 0.05);
    }

    // The x jerk of a ramp heading to target, from its acceleration now and 0.1 ms later, in m/s³.
    static double JerkX(TwistRamp ramp, Twist target)
    {
        var step = TimeSpan.FromTicks(1_000);
        var later = ramp.Next(target, step, Parameters);
        return (later.Acceleration.X.MetersPerSecondSquared - ramp.Acceleration.X.MetersPerSecondSquared)
            / step.TotalSeconds;
    }

    [Fact]
    public void GivenRampAtItsTarget_WhenNextWithTheSameTarget_ThenKeepsThePlan()
    {
        // Given
        var ramp = TwistRamp.AtRest.Next(Forward(5), Tick, Parameters);

        // When
        var next = ramp.Next(Forward(5), Tick, Parameters);

        // Then
        Assert.Equal(ramp.Duration, next.Duration);
        Assert.Equal(ramp.Elapsed + Tick, next.Elapsed);
    }

    [Fact]
    public void GivenRestingRamp_WhenRead_ThenIsAtRestAtZeroTwist()
    {
        // Given
        var ramp = TwistRamp.AtRest;

        // When
        var twist = ramp.Twist;

        // Then
        Assert.True(ramp.IsAtRest);
        Assert.Equal(0.0, twist.Xyz.X.MetersPerSecond);
        Assert.Equal(0.0, twist.Rpy.Y.RadiansPerSecond);
        Assert.False(ramp.Next(Forward(1), Tick, Parameters).IsAtRest);
    }
}
