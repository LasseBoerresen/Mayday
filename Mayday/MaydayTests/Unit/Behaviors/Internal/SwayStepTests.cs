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
    static readonly Xyz Center = Motion.StandingStill.Lean.Xyz;

    static Motion StandingStillShifted(Xyz shift) =>
        Motion.StandingStill with { Lean = new Transform(Center + shift, Q.Unit) };

    public record NextInput(TestId Id, Xyz PreviousShift, Xyz SwayShift, Xyz ExpectedShift)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<NextInput> DataFor_GivenShiftedGoal_WhenNext_ThenAddsTheSwayAndMovesHalfwayToStandingStill() =>
        new()
        {
            new(
                Id: "no sway: halfway back",
                PreviousShift: new Xyz(0.04, -0.02, 0.01),
                SwayShift: Xyz.Zero,
                ExpectedShift: new Xyz(0.02, -0.01, 0.005)),
            new(
                Id: "sway added before moving halfway",
                PreviousShift: new Xyz(0.04, 0, 0),
                SwayShift: new Xyz(0, 0.02, -0.06),
                ExpectedShift: new Xyz(0.02, 0.01, -0.03)),
            new(
                Id: "from standing still",
                PreviousShift: Xyz.Zero,
                SwayShift: new Xyz(-0.03, 0.05, 0.01),
                ExpectedShift: new Xyz(-0.015, 0.025, 0.005)),
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenShiftedGoal_WhenNext_ThenAddsTheSwayAndMovesHalfwayToStandingStill))]
    public void GivenShiftedGoal_WhenNext_ThenAddsTheSwayAndMovesHalfwayToStandingStill(NextInput input)
    {
        // Given
        var previousGoal = StandingStillShifted(input.PreviousShift);

        // When
        var next = SwayStep.Next(previousGoal, Transform.FromXyz(input.SwayShift));

        // Then
        TestObjectFactory.AssertXyzEqual(
            input.Id, Center + input.ExpectedShift, next.Lean.Xyz, Length.FromMillimeters(0.01));
        Assert.True(
            next.Lean.Q.IsOrientationAlmostEqual(Q.Unit),
            TestObjectFactory.TestMessage(input.Id, Q.Unit, next.Lean.Q));
        Assert.Equal(previousGoal.Twist, next.Twist);
        Assert.Equal(previousGoal.StanceRadius, next.StanceRadius);
    }

    [Fact]
    public void GivenSeededRandomAndNoRotation_WhenRandomAmount_ThenShiftsFillTheCubeWithoutRotation()
    {
        // Given
        var random = new Random(8);
        var maxShift = Length.FromCentimeters(7);

        // When
        var amounts = Enumerable.Range(0, 1000)
            .Select(_ => SwayStep.RandomAmount(random, maxShift, Angle.Zero))
            .ToList();

        // Then
        var coordinates = amounts.SelectMany(a => new[] { a.Xyz.X, a.Xyz.Y, a.Xyz.Z }).ToList();
        Assert.All(coordinates, c => Assert.InRange(c.Meters, -maxShift.Meters, maxShift.Meters));
        // Drawn per coordinate from the whole range, not from a smaller shape inside the cube.
        Assert.Contains(amounts, a => Math.Abs(a.Xyz.X.Meters) > 0.065 && Math.Abs(a.Xyz.Y.Meters) > 0.065);
        Assert.All(amounts, a => Assert.True(a.Q.IsOrientationAlmostEqual(Q.Unit), $"Rotation {a.Q}"));
    }

    [Fact]
    public void GivenTwoGeneratorsWithTheSameSeed_WhenRandomAmount_ThenTheyDrawTheSameAmounts()
    {
        // Given
        var first = new Random(8);
        var second = new Random(8);

        // When
        var firstAmounts = Enumerable.Range(0, 10)
            .Select(_ => SwayStep.RandomAmount(first, Length.FromCentimeters(7), Angle.Zero)).ToList();
        var secondAmounts = Enumerable.Range(0, 10)
            .Select(_ => SwayStep.RandomAmount(second, Length.FromCentimeters(7), Angle.Zero)).ToList();

        // Then
        Assert.Equal(firstAmounts, secondAmounts);
    }
}
