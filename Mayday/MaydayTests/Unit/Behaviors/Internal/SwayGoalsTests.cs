using JetBrains.Annotations;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Behaviors.Internal;

[TestSubject(typeof(SwayGoals))]
public class SwayGoalsTests
{
    static readonly DateTimeOffset Start = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GivenNoTargetYet_WhenNext_ThenDrawsATargetArrivingOnePeriodLaterAndWalksTowardItsBodyPose()
    {
        // Given
        var goals = new SwayGoals(new Random(8), ReachBudget.Measured);

        // When
        var next = goals.Next(Start, Transform.Zero);

        // Then
        Assert.True(next.IsNewTarget);
        Assert.Equal(Start + SwayGoals.Period, next.Goal.ArrivalTime);
        Assert.Equal(Start, next.Goal.IssueTime);
        Assert.Equal(next.Target.Lean, next.Goal.Target.Lean);
        Assert.Equal(next.Target.StanceRadius, next.Goal.Target.StanceRadius);
        Assert.Equal(SwayStep.TwistToward(Transform.Zero, next.Target.BodyPose), next.Goal.Target.Twist);
        Assert.True(ReachBudget.Measured.Of(next.Target.Lean) <= 1 + 1e-6);
    }

    [Fact]
    public void GivenATarget_WhenNextWithinItsPeriod_ThenKeepsItsLeanWidthAndArrivalAndRenewsTheTwistFromTheNewPose()
    {
        // Given
        var goals = new SwayGoals(new Random(8), ReachBudget.Measured);
        var first = goals.Next(Start, Transform.Zero);
        var now = Start + 3 * SwayGoals.RenewalInterval;
        var pose = new Transform(
            new Xyz(Length.FromCentimeters(1), Length.FromCentimeters(-1), Length.Zero), Q.FromRpy(new Rpy(0, 0, 0.01)));

        // When
        var next = goals.Next(now, pose);

        // Then
        Assert.False(next.IsNewTarget);
        Assert.Equal(first.Target, next.Target);
        Assert.Equal(first.Goal.ArrivalTime, next.Goal.ArrivalTime);
        Assert.Equal(now, next.Goal.IssueTime);
        Assert.Equal(first.Goal.Target.Lean, next.Goal.Target.Lean);
        Assert.Equal(first.Goal.Target.StanceRadius, next.Goal.Target.StanceRadius);
        Assert.Equal(SwayStep.TwistToward(pose, first.Target.BodyPose), next.Goal.Target.Twist);
    }

    public static TheoryData<TimeSpan> DataFor_GivenATarget_WhenNextNearItsArrival_ThenDrawsTheNextTarget() =>
        new()
        {
            // At its arrival, on a fake clock.
            SwayGoals.Period,
            // A little before, as a renewal on a real clock can come.
            SwayGoals.Period - SwayGoals.RenewalInterval / 2,
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenATarget_WhenNextNearItsArrival_ThenDrawsTheNextTarget))]
    public void GivenATarget_WhenNextNearItsArrival_ThenDrawsTheNextTarget(TimeSpan afterTheFirst)
    {
        // Given
        var goals = new SwayGoals(new Random(8), ReachBudget.Measured);
        var first = goals.Next(Start, Transform.Zero);
        var now = Start + afterTheFirst;

        // When
        var next = goals.Next(now, Transform.Zero);

        // Then
        Assert.True(next.IsNewTarget);
        Assert.NotEqual(first.Target, next.Target);
        Assert.Equal(now + SwayGoals.Period, next.Goal.ArrivalTime);
    }

    [Fact]
    public void GivenATarget_WhenNextJustBeforeHalfARenewalBeforeItsArrival_ThenKeepsIt()
    {
        // Given
        var goals = new SwayGoals(new Random(8), ReachBudget.Measured);
        var first = goals.Next(Start, Transform.Zero);

        // When
        var next = goals.Next(Start + SwayGoals.Period - SwayGoals.RenewalInterval / 2 - TimeSpan.FromTicks(1), Transform.Zero);

        // Then
        Assert.False(next.IsNewTarget);
        Assert.Equal(first.Target, next.Target);
    }

    [Fact]
    public void GivenABodyThatFollowsTheTwistExactly_WhenSwayingAnHour_ThenItsPoseNeverLeavesTheSwayRange()
    {
        // Given
        // The body moves at each goal's twist until the next renewal, in its own frame, as the planner's dead-reckoned
        // pose does.
        var goals = new SwayGoals(new Random(166), ReachBudget.Measured);
        var pose = Transform.Zero;
        var renewals = (int)(TimeSpan.FromHours(1) / SwayGoals.RenewalInterval);
        var farthestShift = Length.Zero;
        var farthestTurn = Angle.Zero;
        var dt = Duration.FromSeconds(SwayGoals.RenewalInterval.TotalSeconds);

        // When
        for (var i = 0; i < renewals; i++)
        {
            var twist = goals.Next(Start + i * SwayGoals.RenewalInterval, pose).Goal.Target.Twist;
            pose += new Transform(
                new Xyz(twist.Xyz.X * dt, twist.Xyz.Y * dt, Length.Zero),
                Q.FromRpy(new Rpy(Angle.Zero, Angle.Zero, twist.Rpy.Y * dt)));
            farthestShift = UnitMath.Max(
                farthestShift,
                Length.FromMeters(Math.Sqrt(Math.Pow(pose.Xyz.X.Meters, 2) + Math.Pow(pose.Xyz.Y.Meters, 2))));
            farthestTurn = UnitMath.Max(farthestTurn, pose.Q.Angle);
        }

        // Then
        // Each renewal moves the body a share of the way straight at its target, in shift and turn alike, so every pose
        // lies between targets within the range; only rounding, in the single-precision rotation most, can leave it.
        Assert.True(
            farthestShift <= SwayStep.MaxBodyShift + Length.FromMicrometers(1),
            $"The body drifted {farthestShift.Centimeters:F3} cm from where it started.");
        Assert.True(
            farthestTurn <= SwayStep.MaxBodyTurn + Angle.FromRevolutions(1e-6),
            $"The body turned {farthestTurn.Revolutions:F4} rev from where it started.");
    }
}
