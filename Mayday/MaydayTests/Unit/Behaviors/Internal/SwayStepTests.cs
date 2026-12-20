using JetBrains.Annotations;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Behaviors.Internal;

[TestSubject(typeof(SwayStep))]
public class SwayStepTests
{
    // Not the measured budget, so the tests show the targets follow the budget they are given.
    static readonly ReachBudget Budget = new(
        maxRotation: Angle.FromRevolutions(0.05),
        maxShift: Length.FromCentimeters(4),
        center: new Xyz(0.01, -0.02, 0.08));

    [Fact]
    public void GivenSeededRandom_WhenRandomTarget_ThenTargetsStayWithinTheBudgetAndFillItToItsEdge()
    {
        // Given
        var random = new Random(8);

        // When
        var targets = Enumerable.Range(0, 1000)
            .Select(_ => SwayStep.RandomTarget(random, Budget))
            .ToList();

        // Then
        var used = targets.Select(Budget.Of).ToList();
        Assert.All(used, u => Assert.True(u <= 1 + 1e-6, $"A target uses {u:F6} of the budget"));
        Assert.All(targets, t => Assert.True(Math.Abs(NormOf(t.Q) - 1) < 1e-5, $"Not unit length: {t.Q}"));
        // Uniform within the budget, most targets lie near its edge, unlike a sway that stays near the centre.
        Assert.True(used.Average() > 0.8, $"The targets use on average only {used.Average():F3} of the budget");
        // The shift and the rotation each reach far into the budget on their own, in some targets.
        Assert.Contains(targets, t => (t.Xyz - Budget.Center).Length > Budget.MaxShift * 0.75);
        Assert.Contains(targets, t => t.Q.Angle > Budget.MaxRotation * 0.75);
    }

    [Fact]
    public void GivenTwoGeneratorsWithTheSameSeed_WhenRandomTarget_ThenTheyDrawTheSameTargets()
    {
        // Given
        var first = new Random(8);
        var second = new Random(8);

        // When
        var firstTargets = Enumerable.Range(0, 10).Select(_ => SwayStep.RandomTarget(first, Budget)).ToList();
        var secondTargets = Enumerable.Range(0, 10).Select(_ => SwayStep.RandomTarget(second, Budget)).ToList();

        // Then
        Assert.Equal(firstTargets, secondTargets);
    }

    [Fact]
    public void GivenSeededRandom_WhenRandomBodyPose_ThenPosesStayOnTheGroundWithinTheSwayRangeAndFillItToItsEdge()
    {
        // Given
        var random = new Random(8);

        // When
        var poses = Enumerable.Range(0, 1000).Select(_ => SwayStep.RandomBodyPose(random)).ToList();

        // Then
        var used = poses.Select(RangeUsedBy).ToList();
        Assert.All(used, u => Assert.True(u <= 1 + 1e-5, $"A pose uses {u:F6} of the sway range"));
        Assert.All(poses, p => Assert.Equal(0, p.Xyz.Z.Meters));
        Assert.All(poses, p => Assert.True(
            Math.Abs(p.Q.X) < 1e-9 && Math.Abs(p.Q.Y) < 1e-9, $"Not a turn about the vertical: {p.Q}"));
        Assert.True(used.Average() > 0.7, $"The poses use on average only {used.Average():F3} of the sway range");
        Assert.Contains(poses, p => ShiftOf(p) > SwayStep.MaxBodyShift * 0.75);
        Assert.Contains(poses, p => p.Q.Angle > SwayStep.MaxBodyTurn * 0.75);
        Assert.Contains(poses, p => YawOf(p) < Angle.Zero);
    }

    [Fact]
    public void GivenSeededRandom_WhenRandomStanceRadius_ThenWidthsStayWithinTheirShareOfTheDefaultAndSpanIt()
    {
        // Given
        var random = new Random(8);
        var largestDifference = Stance.DefaultStanceRadius * SwayStep.MaxStanceWidthShare;

        // When
        var widths = Enumerable.Range(0, 1000).Select(_ => SwayStep.RandomStanceRadius(random)).ToList();

        // Then
        Assert.All(widths, w => Assert.True(
            (w - Stance.DefaultStanceRadius).Abs() <= largestDifference,
            $"{w.Centimeters:F3} cm is more than {largestDifference.Centimeters:F3} cm from the default"));
        Assert.Contains(widths, w => w < Stance.DefaultStanceRadius - largestDifference * 0.9);
        Assert.Contains(widths, w => w > Stance.DefaultStanceRadius + largestDifference * 0.9);
    }

    [Fact]
    public void GivenTwoGeneratorsWithTheSameSeed_WhenRandomBodyPoseAndStanceRadius_ThenTheyDrawTheSameValues()
    {
        // Given
        var first = new Random(8);
        var second = new Random(8);

        // When
        var firstValues = Enumerable.Range(0, 10)
            .Select(_ => (SwayStep.RandomBodyPose(first), SwayStep.RandomStanceRadius(first))).ToList();
        var secondValues = Enumerable.Range(0, 10)
            .Select(_ => (SwayStep.RandomBodyPose(second), SwayStep.RandomStanceRadius(second))).ToList();

        // Then
        Assert.Equal(firstValues, secondValues);
    }

    public static TheoryData<TwistInput> DataFor_GivenPoseAndTarget_WhenTwistToward_ThenWalksTowardTheTargetInTheBodysFrame() =>
        new()
        {
            new(Id: "at the target", Pose: Pose(xCm: 1, yCm: -2, yawRev: 0.01), Target: Pose(xCm: 1, yCm: -2, yawRev: 0.01),
                Expected: TwistOf()),
            new(Id: "ahead", Pose: Pose(), Target: Pose(xCm: 1), Expected: TwistOf(xCmPerS: 1)),
            new(Id: "to the right", Pose: Pose(), Target: Pose(yCm: -1.5), Expected: TwistOf(yCmPerS: -1.5)),
            new(Id: "ahead of a body turned a quarter left, so to its right", Pose: Pose(yawRev: 0.25),
                Target: Pose(xCm: 1, yawRev: 0.25), Expected: TwistOf(yCmPerS: -1)),
            new(Id: "turned left", Pose: Pose(), Target: Pose(yawRev: 0.005), Expected: TwistOf(yawRevPerS: 0.005)),
            new(Id: "turned right", Pose: Pose(yawRev: 0.002), Target: Pose(yawRev: -0.004),
                Expected: TwistOf(yawRevPerS: -0.006)),
            new(Id: "too far to walk at once: scaled to the speed cap, keeping its direction", Pose: Pose(),
                Target: Pose(xCm: 4, yCm: 3), Expected: TwistOf(xCmPerS: 1.6, yCmPerS: 1.2)),
            new(Id: "too far to turn at once: everything scaled to the turn cap", Pose: Pose(),
                Target: Pose(xCm: 1, yawRev: 0.02), Expected: TwistOf(xCmPerS: 0.5, yawRevPerS: 0.01)),
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenPoseAndTarget_WhenTwistToward_ThenWalksTowardTheTargetInTheBodysFrame))]
    public void GivenPoseAndTarget_WhenTwistToward_ThenWalksTowardTheTargetInTheBodysFrame(TwistInput input)
    {
        // When
        var twist = SwayStep.TwistToward(input.Pose, input.Target);

        // Then
        Assert.True(
            Math.Abs((twist.Xyz.X - input.Expected.Xyz.X).CentimetersPerSecond) < 1e-4
            && Math.Abs((twist.Xyz.Y - input.Expected.Xyz.Y).CentimetersPerSecond) < 1e-4
            && Math.Abs((twist.Rpy.Y - input.Expected.Rpy.Y).RevolutionsPerSecond) < 1e-6,
            $"{input.Id}: twist {Describe(twist)}, expected {Describe(input.Expected)}");
        Assert.Equal(Speed.Zero, twist.Xyz.Z);
        Assert.Equal(RotationalSpeed.Zero, twist.Rpy.R);
        Assert.Equal(RotationalSpeed.Zero, twist.Rpy.P);
    }

    public record TwistInput(TestId Id, Transform Pose, Transform Target, Twist Expected)
    {
        public override string ToString() => Id;
    }

    static Transform Pose(double xCm = 0, double yCm = 0, double yawRev = 0) =>
        new(
            new Xyz(Length.FromCentimeters(xCm), Length.FromCentimeters(yCm), Length.Zero),
            Q.FromRpy(new Rpy(0, 0, yawRev)));

    static Twist TwistOf(double xCmPerS = 0, double yCmPerS = 0, double yawRevPerS = 0) =>
        new(
            new XyzSpeed(
                Speed.FromCentimetersPerSecond(xCmPerS), Speed.FromCentimetersPerSecond(yCmPerS), Speed.Zero),
            new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, RotationalSpeed.FromRevolutionsPerSecond(yawRevPerS)));

    static string Describe(Twist twist) =>
        $"({twist.Xyz.X.CentimetersPerSecond:F4}, {twist.Xyz.Y.CentimetersPerSecond:F4}) cm/s, "
        + $"{twist.Rpy.Y.RevolutionsPerSecond:F5} rev/s";

    static Length ShiftOf(Transform pose) =>
        Length.FromMeters(Math.Sqrt(Math.Pow(pose.Xyz.X.Meters, 2) + Math.Pow(pose.Xyz.Y.Meters, 2)));

    static Angle YawOf(Transform pose) => Angle.FromRadians(2 * Math.Atan2(pose.Q.Z, pose.Q.W));

    static double RangeUsedBy(Transform pose) =>
        ShiftOf(pose) / SwayStep.MaxBodyShift + YawOf(pose).Abs() / SwayStep.MaxBodyTurn;

    static double NormOf(Q q) => Math.Sqrt(q.W * q.W + q.X * q.X + q.Y * q.Y + q.Z * q.Z);
}
