using JetBrains.Annotations;
using Mayday.Robots.Base;
using Moq;
using RobotDomain.Behavior;
using Xunit;

namespace MaydayTests.Unit.Robots.Base;

[TestSubject(typeof(MaydayRobot))]
public class MaydayRobotTests
{
    [Fact]
    public void GivenRobot_WhenStopNow_ThenCancelsItsLoopsAtOnceWithoutAskingTheBehavior()
    {
        // Given
        using CancellationTokenSource cts = new();
        var behavior = new Mock<BehaviorController>();
        var may = new MaydayRobot(behavior.Object, cts);

        // When
        may.StopNow();

        // Then
        Assert.True(cts.IsCancellationRequested);
        behavior.Verify(b => b.StopAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GivenBehaviorThatOutlastsTheDeadline_WhenStopAsync_ThenCancelsItsLoopsOnlyAfterTheDeadline()
    {
        // Given
        using CancellationTokenSource cts = new();
        var cancelledWhenAskedToStop = true;
        var behavior = new Mock<BehaviorController>();
        behavior
            .Setup(b => b.StopAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken deadline) =>
            {
                cancelledWhenAskedToStop = cts.IsCancellationRequested;
                // Never stops by itself: completes when the deadline passes, without failing.
                return Task.Delay(Timeout.Infinite, deadline).ContinueWith(_ => { }, TaskScheduler.Default);
            });
        var may = new MaydayRobot(behavior.Object, cts);

        // When
        await may.StopAsync(TimeSpan.FromMilliseconds(50));

        // Then
        Assert.False(cancelledWhenAskedToStop);
        Assert.True(cts.IsCancellationRequested);
    }
}
