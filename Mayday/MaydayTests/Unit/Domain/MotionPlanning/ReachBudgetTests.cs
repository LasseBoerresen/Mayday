using System.Numerics;
using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning;

[TestSubject(typeof(ReachBudget))]
public class ReachBudgetTests
{
    // Test limits, not the measured ones: R0 = 0.05 rev, T0 = 4 cm, around a centre 8 cm up.
    static readonly Xyz Center = new(0, 0, 0.08);
    static readonly ReachBudget Budget = new(Angle.FromRevolutions(0.05), Length.FromCentimeters(4), Center);
    static readonly Length StanceRadius = Length.FromMeters(0.2);

    static Q Rotation(Vector3 axis, double revolutions) => Q.FromAxisAngle(axis, Angle.FromRevolutions(revolutions));

    static Transform Lean(Q rotation, Xyz shift) => new(Center + shift, rotation);

    public record ClampInput(
        TestId Id, Transform Lean, double BudgetExpected, bool ClampedExpected, Transform LeanExpected)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<ClampInput> DataFor_GivenLean_WhenClamp_ThenScalesOnlyLeansOverBudget()
    {
        var x2cm = new Xyz(0.02, 0, 0);

        return new()
        {
            new(
                Id: "within budget: 0.02 rev roll and 1 cm shift",
                Lean: Lean(Rotation(Vector3.UnitX, 0.02), new Xyz(0.01, 0, 0)),
                BudgetExpected: 0.4 + 0.25,
                ClampedExpected: false,
                LeanExpected: Lean(Rotation(Vector3.UnitX, 0.02), new Xyz(0.01, 0, 0))),
            new(
                Id: "exactly the budget: 0.025 rev roll and 2 cm shift",
                Lean: Lean(Rotation(Vector3.UnitX, 0.025), x2cm),
                BudgetExpected: 1.0,
                ClampedExpected: false,
                LeanExpected: Lean(Rotation(Vector3.UnitX, 0.025), x2cm)),
            new(
                Id: "rotation only, twice the budget",
                Lean: Lean(Rotation(Vector3.UnitX, 0.1), Xyz.Zero),
                BudgetExpected: 2.0,
                ClampedExpected: true,
                LeanExpected: Lean(Rotation(Vector3.UnitX, 0.05), Xyz.Zero)),
            new(
                Id: "shift only, twice the budget",
                Lean: Lean(Q.Unit, new Xyz(0, 0.08, 0)),
                BudgetExpected: 2.0,
                ClampedExpected: true,
                LeanExpected: Lean(Q.Unit, new Xyz(0, 0.04, 0))),
            new(
                Id: "both, 1.3 times the budget",
                Lean: Lean(Rotation(Vector3.UnitY, 0.04), new Xyz(0, 0, 0.02)),
                BudgetExpected: 0.8 + 0.5,
                ClampedExpected: true,
                LeanExpected: Lean(Rotation(Vector3.UnitY, 0.04 / 1.3), new Xyz(0, 0, 0.02 / 1.3))),
            new(
                Id: "oblique axis and diagonal shift, 1.5 times the budget",
                Lean: Lean(Rotation(Vector3.Normalize(new Vector3(1, 1, 1)), 0.05), new Xyz(-0.01, 0.01, 0.01 * Math.Sqrt(2))),
                BudgetExpected: 1.0 + 0.5,
                ClampedExpected: true,
                LeanExpected: Lean(
                    Rotation(Vector3.Normalize(new Vector3(1, 1, 1)), 0.05 / 1.5),
                    new Xyz(-0.01 / 1.5, 0.01 / 1.5, 0.01 * Math.Sqrt(2) / 1.5))),
            new(
                Id: "rotation stored with W < 0, twice the budget",
                Lean: Lean(-Rotation(Vector3.UnitX, 0.1), Xyz.Zero),
                BudgetExpected: 2.0,
                ClampedExpected: true,
                LeanExpected: Lean(Rotation(Vector3.UnitX, 0.05), Xyz.Zero)),
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenLean_WhenClamp_ThenScalesOnlyLeansOverBudget))]
    public void GivenLean_WhenClamp_ThenScalesOnlyLeansOverBudget(ClampInput input)
    {
        // Given
        var motion = new Motion(Twist.Zero, input.Lean, StanceRadius);

        // When
        var clamp = Budget.Clamp(motion);

        // Then
        Assert.True(
            // Q builds rotations in float precision.
            Math.Abs(clamp.Budget - input.BudgetExpected) < 1e-5,
            $"{input.Id}: expected budget {input.BudgetExpected}, got {clamp.Budget}");
        Assert.Equal(input.ClampedExpected, clamp.WasClamped);

        if (!input.ClampedExpected)
            Assert.Same(motion, clamp.Motion);

        var lean = clamp.Motion.Lean;
        TestObjectFactory.AssertXyzEqual(input.Id, input.LeanExpected.Xyz, lean.Xyz, Length.FromMillimeters(0.01));
        Assert.True(
            lean.Q.IsOrientationAlmostEqual(input.LeanExpected.Q),
            TestObjectFactory.TestMessage(input.Id, input.LeanExpected.Q, lean.Q));
        Assert.Equal(motion.Twist, clamp.Motion.Twist);
        Assert.Equal(motion.StanceRadius, clamp.Motion.StanceRadius);
    }

    public record LowInput(
        TestId Id, Transform Lean, double BudgetExpected, bool ClampedExpected, Transform LeanExpected)
    {
        public override string ToString() => Id;
    }

    // Shifts reach down to 0.04 m; the lowest height is 0.01 m.
    public static TheoryData<LowInput> DataFor_GivenLeanBelowTheShifts_WhenClamp_ThenIsUprightCentredAndNoLowerThanTheLowest()
    {
        static Transform Upright(double height) => Transform.FromXyz(new Xyz(0, 0, height));

        return new()
        {
            new("upright and centred", Upright(0.025), 1, ClampedExpected: false, Upright(0.025)),
            new("at the lowest height", Upright(0.01), 1, ClampedExpected: false, Upright(0.01)),
            new("below the lowest height", Upright(-0.01), 1.5, ClampedExpected: true, Upright(0.01)),
            new(
                "rolled",
                Upright(0.025) with { Q = Rotation(Vector3.UnitX, 0.01) }, 1.2, ClampedExpected: true, Upright(0.025)),
            new("to the side", Transform.FromXyz(new Xyz(0.02, 0, 0.025)), 1.5, ClampedExpected: true, Upright(0.025)),
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenLeanBelowTheShifts_WhenClamp_ThenIsUprightCentredAndNoLowerThanTheLowest))]
    public void GivenLeanBelowTheShifts_WhenClamp_ThenIsUprightCentredAndNoLowerThanTheLowest(LowInput input)
    {
        // Given
        var budget = new ReachBudget(
            Budget.MaxRotation, Budget.MaxShift, Center, lowestHeight: Length.FromMeters(0.01));
        var motion = new Motion(Twist.Zero, input.Lean, StanceRadius);

        // When
        var clamp = budget.Clamp(motion);

        // Then
        Assert.Equal(input.BudgetExpected, clamp.Budget, 1e-5);
        Assert.Equal(input.ClampedExpected, clamp.WasClamped);
        TestObjectFactory.AssertXyzEqual(
            input.Id, input.LeanExpected.Xyz, clamp.Motion.Lean.Xyz, Length.FromMillimeters(0.01));
        Assert.True(clamp.Motion.Lean.Q.IsOrientationAlmostEqual(input.LeanExpected.Q));
    }

    [Fact]
    public void GivenALowestHeightAboveTheShifts_WhenCreate_ThenThrows()
    {
        // Given
        var lowest = Center.Z - Budget.MaxShift + Length.FromMeters(0.001);

        // When
        var create = () => new ReachBudget(Budget.MaxRotation, Budget.MaxShift, Center, lowest);

        // Then
        Assert.Throws<ArgumentOutOfRangeException>(create);
    }

    [Fact]
    public void GivenLeanOverBudget_WhenClamp_ThenClampedLeanUsesTheWholeBudget()
    {
        // Given
        var motion = new Motion(
            Twist.Zero, Lean(Rotation(Vector3.UnitY, 0.04), new Xyz(0, 0, 0.02)), StanceRadius);

        // When
        var clamp = Budget.Clamp(motion);

        // Then
        var budgetAfter = Budget.Of(clamp.Motion.Lean);
        Assert.True(Math.Abs(budgetAfter - 1.0) < 1e-5, $"Expected the clamped lean to use 1, got {budgetAfter}");
    }

    public record LimitInput(TestId Id, Angle MaxRotation, Length MaxShift)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<LimitInput> DataFor_GivenNonPositiveLimit_WhenCreate_ThenThrows() =>
        new()
        {
            new(Id: "zero rotation", MaxRotation: Angle.Zero, MaxShift: Length.FromCentimeters(4)),
            new(Id: "negative rotation", MaxRotation: Angle.FromRevolutions(-0.05), MaxShift: Length.FromCentimeters(4)),
            new(Id: "zero shift", MaxRotation: Angle.FromRevolutions(0.05), MaxShift: Length.Zero),
            new(Id: "negative shift", MaxRotation: Angle.FromRevolutions(0.05), MaxShift: Length.FromCentimeters(-4)),
        };

    [Theory]
    [MemberData(nameof(DataFor_GivenNonPositiveLimit_WhenCreate_ThenThrows))]
    public void GivenNonPositiveLimit_WhenCreate_ThenThrows(LimitInput input)
    {
        // When
        var create = () => new ReachBudget(input.MaxRotation, input.MaxShift, Center);

        // Then
        Assert.Throws<ArgumentOutOfRangeException>(create);
    }
}
