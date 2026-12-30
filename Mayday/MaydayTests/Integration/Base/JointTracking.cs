using Mayday.Domain;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;

namespace MaydayTests.Integration.Base;

/// <summary>Compares where a structure's joints are with where they were last sent.</summary>
internal static class JointTracking
{
    /// <summary>
    /// Asserts that every measured joint angle lies within <paramref name="tolerance"/> of its commanded one, and writes
    /// the largest difference to <paramref name="output"/>. For a robot at rest: a joint on its way lags its goal.
    /// </summary>
    internal static void AssertAtCommandedAngles(
        MaydayStructure structure, Angle tolerance, string when, ITestOutputHelper output)
    {
        var commanded = structure.GetCommandedPostures().Target;
        var measured = structure.GetPostures();
        var differences = MaydayLegId.AllLegIds
            .SelectMany(legId => DifferencesOf(legId, measured[legId] - commanded[legId]))
            .OrderByDescending(d => d.Difference.Abs())
            .ToList();
        output.WriteLine($"{when}, largest differences: {string.Join("; ", differences.Take(3))}.");

        var tooFar = differences.Where(d => d.Difference.Abs() > tolerance).ToList();
        Assert.True(
            tooFar.Count == 0,
            $"{when}, joints more than {tolerance.Revolutions:F3} rev from their goal: {string.Join("; ", tooFar)}.");
    }

    static IEnumerable<JointDifference> DifferencesOf(MaydayLegId legId, MaydayLegPosture difference) =>
    [
        new(legId, "coxa", difference.CoxaAngle),
        new(legId, "femur", difference.FemurAngle),
        new(legId, "tibia", difference.TibiaAngle),
    ];

    sealed record JointDifference(MaydayLegId LegId, string Joint, Angle Difference)
    {
        public override string ToString() =>
            $"{LegId.Side} {LegId.SidePosition} {Joint} {Difference.Revolutions:F4} rev";
    }
}
