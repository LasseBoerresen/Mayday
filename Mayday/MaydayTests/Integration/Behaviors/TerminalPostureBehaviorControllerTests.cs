using JetBrains.Annotations;
using Mayday.Behaviors;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using TestSupport;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

[TestSubject(typeof(TerminalPostureBehaviorController))]
public class TerminalPostureBehaviorControllerTests
{
    [Fact]
    public void GivenTerminalWithStandWide_WhenStart_ThenEveryLegEndsStandingWide()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new DefaultMaydayDirectMotionCommander(structure);
        var terminal = new TestTerminal(new Queue<string>([nameof(PostureCommand.StandWide)]));
        var controller = new TerminalPostureBehaviorController(
            commander, structure, terminal, CancellationToken.None, TimeProvider.System);

        // When
        controller.Start();

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.StandingWide, posture));
    }
}
