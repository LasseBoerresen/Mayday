namespace Test.Utilities;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

/// <summary>
/// Marks a test that drives the real robot. Skips unless <see cref="TestConfiguration.IsRobotClearToMove"/> holds, and
/// carries the trait <c>Tier=Physical</c>, which the Stop hook's gate excludes; the pre-push gate runs it on the robot
/// (ADR 0011).
/// </summary>
[TraitDiscoverer("Test.Utilities.PhysicalRobotTraitDiscoverer", "TestSupport")]
[AttributeUsage(AttributeTargets.Method)]
public sealed class PhysicalRobotFactAttribute : FactAttribute, ITraitAttribute
{
    public PhysicalRobotFactAttribute()
    {
        if (!TestConfiguration.IsRobotClearToMove())
            Skip = TestConfiguration.MaydayRobotIsNotClearToMoveReason;
    }
}

/// <summary>Turns the physical robot test attributes into the filterable trait xUnit reports.</summary>
public sealed class PhysicalRobotTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        yield return new("Tier", "Physical");
    }
}
