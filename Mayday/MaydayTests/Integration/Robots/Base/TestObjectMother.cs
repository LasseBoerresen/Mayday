using Mayday.Robots;
using MaydayTests.Unit.Base;
using RobotDomain.Time;

namespace MaydayTests.Integration.Robots.Base;

/// <inheritdoc/>
internal class TestObjectMother
{
    internal static MaydayRobotFactory MaydayRobotFactory
        // Builds the real hardware factory, which physical tests use, so keep the production fail-fast behavior.
        => new(
            MaydayTests.Integration.Domain.Base.TestObjectMother.LegPostureByPositionMap,
            new InMemoryLegRegionsRepo(),
            new FailFastFatalErrorHandler());
}
