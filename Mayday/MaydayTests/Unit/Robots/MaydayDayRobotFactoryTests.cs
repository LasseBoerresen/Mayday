using AwesomeAssertions;
using Mayday.Robots;
using MaydayTests.Integration.Behaviors.Base;
using MaydayTests.Integration.Robots.Base;
using TestSupport;
using Xunit;

namespace MaydayTests.Unit.Robots;

public class MaydayDayRobotFactoryTests
{
    [Fact]
    public void GivenMaydayRobotFactory_WhenCreateWithSwayBehavior__ThenIsNotNull()
    {
        // Given
        TimeProvider timeProvider = TimeProvider.System;
        var maydayRobotFactory = TestObjectMother.MaydayRobotFactory;

        // When
        var maydayRobotEff = maydayRobotFactory.CreateWithSwayBehavior(timeProvider);

        // Then
        maydayRobotEff.Map(mr => mr.Should().NotBeNull());
    }
    
    [Fact]
    public void GivenMaydayRobotFactory_WhenCreateWithKeyboardBehavior_ThenIsNotNull()
    {
        // Given
        var maydayRobotFactory = TestObjectMother.MaydayRobotFactory;

        // When
        var maydayRobotEff = maydayRobotFactory.CreateWithKeyboardBehavior(
            new TestKeyboard(), new TestScreen(), TimeProvider.System);

        // Then
        Assert.NotNull(maydayRobotEff);
    }

    // TODO Test that it actually has a the right behavior. By mocking
    //  BehaviorController and checking a method is called on it by the robot.  
}
