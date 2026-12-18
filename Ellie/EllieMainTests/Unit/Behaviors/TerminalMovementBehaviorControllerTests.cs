using EllieMain.Behaviors;
using EllieMain.MotionPlanning;
using JetBrains.Annotations;
using Moq;
using TestSupport;

namespace EllieMainTests.Unit.Behaviors;

[TestSubject(typeof(TerminalMovementBehaviorController))]
public class TerminalMovementBehaviorControllerTests
{
    [Fact]
    public void GivenEmptyTerminal_WhenStartRunsToItsEnd_ThenSleepsWithoutThrowing()
    {
        // Given
        var controller = new TerminalMovementBehaviorController(
            new Mock<EllieMotionPlanner>().Object,
            new TestTerminal(new Queue<string>()),
            TimeProvider.System,
            CancellationToken.None);

        // When
        var exception = Record.Exception(() => controller.Start());

        // Then
        Assert.Null(exception);
    }
}
