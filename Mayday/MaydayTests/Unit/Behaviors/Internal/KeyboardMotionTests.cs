using JetBrains.Annotations;
using Mayday.Behaviors;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Behaviors.Internal;

[TestSubject(typeof(KeyboardMotion))]
public class KeyboardMotionTests
{
    static readonly WalkingParameters Limits = WalkingParameters.Default;

    // What one press changes, written out here so a changed step shows as a failing test.
    static readonly Speed SpeedStep = Speed.FromMetersPerSecond(0.01);
    static readonly RotationalSpeed TurnStep = RotationalSpeed.FromRevolutionsPerSecond(0.01);
    static readonly Length HeightStep = Length.FromMeters(0.01);
    static readonly Length ShiftStep = Length.FromMeters(0.004);
    static readonly Angle TiltStep = Angle.FromRevolutions(0.005);

    public record TestInput(TestId Id, ConsoleKey Key, Motion Expected);

    public static TheoryData<TestInput> OnePress =>
    [
        new(new("Forward"), ConsoleKey.W, Walking(forward: SpeedStep)),
        new(new("Backward"), ConsoleKey.S, Walking(forward: -SpeedStep)),
        new(new("To the left"), ConsoleKey.Q, Walking(left: SpeedStep)),
        new(new("To the right"), ConsoleKey.E, Walking(left: -SpeedStep)),
        new(new("Turn left"), ConsoleKey.A, Walking(turnLeft: TurnStep)),
        new(new("Turn right"), ConsoleKey.D, Walking(turnLeft: -TurnStep)),
        new(new("Raise"), ConsoleKey.R, Leaning(up: HeightStep)),
        new(new("Lower"), ConsoleKey.F, Leaning(up: -HeightStep)),
        new(new("Shift forward"), ConsoleKey.UpArrow, Leaning(forward: ShiftStep)),
        new(new("Shift back"), ConsoleKey.DownArrow, Leaning(forward: -ShiftStep)),
        new(new("Shift left"), ConsoleKey.LeftArrow, Leaning(left: ShiftStep)),
        new(new("Shift right"), ConsoleKey.RightArrow, Leaning(left: -ShiftStep)),
        new(new("Twist left"), ConsoleKey.U, Leaning(yaw: TiltStep)),
        new(new("Twist right"), ConsoleKey.O, Leaning(yaw: -TiltStep)),
        new(new("Front down"), ConsoleKey.I, Leaning(pitch: TiltStep)),
        new(new("Front up"), ConsoleKey.K, Leaning(pitch: -TiltStep)),
        new(new("Tilt left"), ConsoleKey.J, Leaning(roll: -TiltStep)),
        new(new("Tilt right"), ConsoleKey.L, Leaning(roll: TiltStep)),
        new(new("Widen"), ConsoleKey.X, Motion.StandingStill with { StanceRadius = Length.FromMeters(0.225) }),
        new(new("Narrow, to the narrowest"), ConsoleKey.Z, Motion.StandingStill with { StanceRadius = Length.FromMeters(0.21) }),
        new(new("Sit"), ConsoleKey.G, Motion.Sitting),
    ];

    [Theory]
    [MemberData(nameof(OnePress))]
    public void GivenStandingStill_WhenPress_ThenTheMotionChangesOneStep(TestInput input)
    {
        // When
        var motion = Press(Motion.StandingStill, input.Key);

        // Then
        AssertAlmostEqual(input.Expected, motion);
    }

    [Theory]
    [InlineData(ConsoleKey.I, 1, 0)]
    [InlineData(ConsoleKey.K, -1, 0)]
    [InlineData(ConsoleKey.J, 0, 1)]
    [InlineData(ConsoleKey.L, 0, -1)]
    public void GivenStandingStill_WhenPressATiltKey_ThenTheBodysSideOnThatSideGoesDown(ConsoleKey key, int forward, int left)
    {
        // When
        var lean = Press(Motion.StandingStill, key).Lean;

        // Then: x points forward and y to the left.
        Assert.True(lean.Q.Rotate(new Xyz(forward, left, 0)).Z < Length.FromMeters(-0.02));
    }

    [Fact]
    public void GivenKeysHeldDown_WhenPress_ThenTheTwistStopsAtTheFastestMaydayWalksAndTurns()
    {
        // When
        var motion = Press(
            Motion.StandingStill,
            [.. Enumerable.Repeat(ConsoleKey.W, 20), .. Enumerable.Repeat(ConsoleKey.A, 20)]);

        // Then
        Assert.Equal(Limits.MaxSpeed.MetersPerSecond, motion.Twist.Xyz.X.MetersPerSecond, 1e-9);
        Assert.Equal(Limits.MaxTurnRate.RevolutionsPerSecond, motion.Twist.Rpy.Y.RevolutionsPerSecond, 1e-9);
    }

    [Fact]
    public void GivenWalkingForwardAtFullSpeed_WhenPressSideways_ThenTheWalkTurnsThatWayAtTheSameSpeed()
    {
        // Given
        var forward = Press(Motion.StandingStill, [.. Enumerable.Repeat(ConsoleKey.W, 20)]);

        // When
        var motion = Press(forward, ConsoleKey.Q, ConsoleKey.Q);

        // Then
        Assert.Equal(Limits.MaxSpeed.MetersPerSecond, SpeedOf(motion).MetersPerSecond, 1e-9);
        Assert.InRange(motion.Twist.Xyz.Y, SpeedStep, Limits.MaxSpeed);
        Assert.InRange(motion.Twist.Xyz.X, SpeedStep, Limits.MaxSpeed);
    }

    [Theory]
    [InlineData(ConsoleKey.W, ConsoleKey.S)]
    [InlineData(ConsoleKey.Q, ConsoleKey.E)]
    [InlineData(ConsoleKey.A, ConsoleKey.D)]
    public void GivenThreeSteps_WhenPressTheOppositeKeyThreeTimes_ThenTheTwistIsExactlyZero(ConsoleKey key, ConsoleKey opposite)
    {
        // When
        var motion = Press(Motion.StandingStill, key, key, key, opposite, opposite, opposite);

        // Then
        Assert.Equal(0, motion.Twist.Xyz.X.MetersPerSecond);
        Assert.Equal(0, motion.Twist.Xyz.Y.MetersPerSecond);
        Assert.Equal(0, motion.Twist.Rpy.Y.RevolutionsPerSecond);
    }

    [Fact]
    public void GivenWalkingLeanedAndWide_WhenPressSpace_ThenOnlyTheTwistIsCleared()
    {
        // Given
        var walking = Press(Motion.StandingStill, ConsoleKey.W, ConsoleKey.A, ConsoleKey.I, ConsoleKey.X);

        // When
        var motion = Press(walking, ConsoleKey.Spacebar);

        // Then
        AssertAlmostEqual(walking with { Twist = Twist.Zero }, motion);
    }

    [Fact]
    public void GivenWalkingLeanedAndWide_WhenPressC_ThenOnlyTheTwistIsKept()
    {
        // Given
        var walking = Press(Motion.StandingStill, ConsoleKey.W, ConsoleKey.A, ConsoleKey.I, ConsoleKey.X);

        // When
        var motion = Press(walking, ConsoleKey.C);

        // Then
        AssertAlmostEqual(Motion.StandingStill with { Twist = walking.Twist }, motion);
    }

    [Fact]
    public void GivenWalking_WhenPressG_ThenSitsWithoutATwistAndTheNextPressStandsStill()
    {
        // Given
        var walking = Press(Motion.StandingStill, ConsoleKey.W);

        // When
        var sitting = Press(walking, ConsoleKey.G);
        var ignoredWalk = Press(sitting, ConsoleKey.W);
        var standing = Press(ignoredWalk, ConsoleKey.G);

        // Then
        Assert.Equal(Motion.Sitting, sitting);
        Assert.Equal(Motion.Sitting, ignoredWalk);
        Assert.Equal(Motion.StandingStill, standing);
    }

    [Fact]
    public void GivenWalking_WhenLoweringStepByStep_ThenTheBodyGetsDownToSittingAndTheTwistIsClearedOnceLow()
    {
        // When
        var motion = Press(
            Motion.StandingStill, [ConsoleKey.W, ConsoleKey.I, .. Enumerable.Repeat(ConsoleKey.F, 15)]);

        // Then
        AssertAlmostEqual(Motion.Sitting, motion);
    }

    [Fact]
    public void GivenAnyKeysInAnyOrder_WhenPress_ThenThePlannerNeverHasToClampTheMotion()
    {
        // Given
        Random random = new(164);
        var motion = Motion.StandingStill;

        for (var press = 0; press < 5000; press++)
        {
            // When
            var key = KeyboardMotion.Bindings[random.Next(KeyboardMotion.Bindings.Count)].Key;
            motion = Press(motion, key);

            // Then
            Assert.False(ReachBudget.Measured.Clamp(motion).WasClamped, $"Press {press}, {key}: {motion.Lean}");
            Assert.InRange(motion.StanceRadius, Limits.StanceWidthRange.Min, Limits.StanceWidthRange.Max);
            Assert.InRange(
                SpeedOf(motion), Speed.Zero, Limits.MaxSpeed + Speed.FromMetersPerSecond(1e-9));
            Assert.InRange(motion.Twist.Rpy.Y, -Limits.MaxTurnRate, Limits.MaxTurnRate);
        }
    }

    [Fact]
    public void GivenAKeyWithoutABinding_WhenPress_ThenNone()
    {
        Assert.True(KeyboardMotion.Press(ConsoleKey.F12, Motion.StandingStill).IsNone);
    }

    [Fact]
    public void GivenTheBindings_WhenListed_ThenEachKeyIsBoundOnceAndQuittingHasItsOwnKey()
    {
        var keys = KeyboardMotion.Bindings.Select(b => b.Key).Append(KeyboardBehaviorController.QuitKey).ToList();

        Assert.Equal(keys.Distinct(), keys);
    }

    static Motion Press(Motion motion, params ConsoleKey[] keys) =>
        keys.Aggregate(
            motion,
            (m, key) => KeyboardMotion.Press(key, m).IfNone(() => throw new InvalidOperationException($"{key} is unbound.")));

    static Speed SpeedOf(Motion motion) =>
        Speed.FromMetersPerSecond(
            double.Hypot(motion.Twist.Xyz.X.MetersPerSecond, motion.Twist.Xyz.Y.MetersPerSecond));

    static Motion Walking(Speed forward = default, Speed left = default, RotationalSpeed turnLeft = default) =>
        Motion.StandingStill with
        {
            Twist = new Twist(XyzSpeed.Zero with { X = forward, Y = left }, RpySpeed.Zero with { Y = turnLeft }),
        };

    static Motion Leaning(
        Length forward = default,
        Length left = default,
        Length up = default,
        Angle roll = default,
        Angle pitch = default,
        Angle yaw = default) =>
        Motion.StandingStill with
        {
            Lean = new Transform(
                Motion.StandingStill.Lean.Xyz + new Xyz(forward, left, up), Q.FromRpy(new Rpy(roll, pitch, yaw))),
        };

    static void AssertAlmostEqual(Motion expected, Motion actual)
    {
        Assert.Equal(expected.Twist.Xyz.X.MetersPerSecond, actual.Twist.Xyz.X.MetersPerSecond, 1e-9);
        Assert.Equal(expected.Twist.Xyz.Y.MetersPerSecond, actual.Twist.Xyz.Y.MetersPerSecond, 1e-9);
        Assert.Equal(expected.Twist.Rpy.Y.RevolutionsPerSecond, actual.Twist.Rpy.Y.RevolutionsPerSecond, 1e-9);
        Assert.True((expected.Lean.Xyz - actual.Lean.Xyz).Length < Length.FromMeters(1e-6), $"{actual.Lean}");
        // Q computes rotations in float precision.
        Assert.True((expected.Lean.Q - actual.Lean.Q).Angle < Angle.FromRevolutions(2e-4), $"{actual.Lean}");
        Assert.Equal(expected.StanceRadius.Meters, actual.StanceRadius.Meters, 1e-9);
    }
}
