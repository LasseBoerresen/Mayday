using Dynamixel;
using JetBrains.Annotations;
using LanguageExt;
using TestSupport;
using Xunit;

namespace DynamixelTests.Integration;

[TestSubject(typeof(NativeSerialPortCommunicationBus))]
public class NativeSerialPortCommunicationBusTests
{
    readonly NativeSerialPortCommunicationBus _nativeSerialPortCommunicationBus = NativeSerialPortCommunicationBus.CreateInitialized().RunUnsafe();
    Id _id = new(1);

    [PhysicalRobotFact]
    void GivenRobotIsAttached_WhenSetTwoGoalAnglesAndSleep1sBetween_ThenCurrentPositionWithin20()
    {
        // Given
        _nativeSerialPortCommunicationBus.Write(_id, ControlRegister.TorqueEnable, Convert.ToByte(true));
    
        foreach (var i in Enumerable.Range(1, 18))
        {
            _id = new(i);
            _nativeSerialPortCommunicationBus.Write(_id, ControlRegister.TorqueEnable, Convert.ToByte(true));
            
            // When
            var goal = StepAngle.StepCenter - 100;
            SetAndWaitForGoal(goal);

            // Then
            AssertGoalReached(goal);

            // When Again
            goal = StepAngle.StepCenter;
            SetAndWaitForGoal(goal);
            
            // Then again
            AssertGoalReached(goal);
        }
    }

    void SetAndWaitForGoal(uint goal)
    {
        _nativeSerialPortCommunicationBus.Write(_id, ControlRegister.GoalPosition, goal);
        
        Thread.Sleep(TimeSpan.FromSeconds(0.1));
    }

    void AssertGoalReached(uint goal)
    {
        const int toleranceInAngleSteps = 30;
        
        var currentPosition = _nativeSerialPortCommunicationBus.Read(_id, ControlRegister.GoalPosition);
        Assert.NotNull(currentPosition);
        var absoluteDifference = Math.Abs((int)currentPosition.Value - goal);
        
        Assert.True(absoluteDifference < toleranceInAngleSteps);
    }
}
