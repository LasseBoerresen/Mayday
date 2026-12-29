using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace TestSupport;

/// <summary>
/// Marks a test that drives the real robot and asks the watching human, through <see cref="HumanVerifier"/>,
/// whether the robot did what the test expects. Use it for behavior no sensor can report yet.
/// </summary>
/// <remarks>
/// Skips unless both <see cref="TestConfiguration.IsRobotClearToMove"/> and <see cref="TestConfiguration.IsHumanPresent"/>
/// hold. Carries the trait <c>Tier=Manual</c>, so <c>dotnet test --filter "Tier=Manual"</c> runs only these tests.
/// </remarks>
[TraitDiscoverer("TestSupport.ManualRobotTraitDiscoverer", "TestSupport")]
[AttributeUsage(AttributeTargets.Method)]
public sealed class ManualRobotFactAttribute : FactAttribute, ITraitAttribute
{
    public ManualRobotFactAttribute()
    {
        // One statement, so the coverage of these lines does not depend on the robot (ADR 0018).
        Skip = !TestConfiguration.IsRobotClearToMove() ? TestConfiguration.MaydayRobotIsNotClearToMoveReason
            : !TestConfiguration.IsHumanPresent() ? TestConfiguration.MaydayHumanIsNotPresentReason
            : null;
    }
}

/// <summary>Turns <see cref="ManualRobotFactAttribute"/> into the filterable trait xUnit reports.</summary>
public sealed class ManualRobotTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        yield return new("Tier", "Manual");
    }
}
