using JetBrains.Annotations;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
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

    static double NormOf(Q q) => Math.Sqrt(q.W * q.W + q.X * q.X + q.Y * q.Y + q.Z * q.Z);
}
