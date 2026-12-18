using Generic.Terminals;
using JetBrains.Annotations;
using LanguageExt;
using Mayday.Robots;
using Mayday.Robots.Base;
using MaydayTests.Integration.Robots;
using MaydayTests.Integration.Robots.Base;
using TestSupport;

namespace MaydayTests.Integration;

[TestSubject(typeof(MaydayRobot))]
public class MaydayRobotTests
{
    static readonly Terminal Terminal = new TestTerminal([]);
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    
    [PhysicalRobotFact]
    void GivenMayWithTerminalPostureBehaviorController_WhenStartThenSleepThenStop_ThenSucceeds()
    {
        // Given
        var may = TestObjectMother.MaydayRobotFactory
            .CreateWithTerminalPostureBehaviorController(Terminal, TimeProvider)
            .RunUnsafe();

        // When
        Task.Run(may.Start);
        
        Thread.Sleep(TimeSpan.FromSeconds(0.5));

        may.Stop();

        // Then
        // Succeeds
    }
    
    [PhysicalRobotFact]
    void GivenMayWithBabyLegsBehaviorController_WhenStartThenSleepThenStop_ThenSucceeds()
    {
        // Given
        var may = TestObjectMother.MaydayRobotFactory
            .CreateWithBabyLegsBehaviorController(TimeProvider)
            .RunUnsafe();

        // When
        Task.Run(may.Start);
        
        Thread.Sleep(TimeSpan.FromSeconds(0.5));

        may.Stop();

        // Then
        // Succeeds
    }
    
    [PhysicalRobotFact]
    void GivenMayWithSwayBehavior_WhenStartThenSleepThenStop_ThenSucceeds()
    {
        // Given
        var may = TestObjectMother.MaydayRobotFactory
            .CreateWithSwayBehavior(TimeProvider)
            .RunUnsafe();

        // When
        Task.Run(may.Start);
        
        Thread.Sleep(TimeSpan.FromSeconds(0.5));

        may.Stop();

        // Then
        // Succeeds
    }
}
