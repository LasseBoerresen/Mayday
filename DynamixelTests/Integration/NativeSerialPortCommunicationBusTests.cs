using Dynamixel;
using JetBrains.Annotations;
using LanguageExt;
using TestSupport;
using UnitsNet;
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
            var goal = StepAngle.ToSteps(SittingTallAngleOf(i) + FirstGoalOffset);
            SetAndWaitForGoal(goal);

            // Then
            AssertGoalReached(goal);

            // When Again
            goal = StepAngle.ToSteps(SittingTallAngleOf(i));
            SetAndWaitForGoal(goal);

            // Then again
            AssertGoalReached(goal);
        }
    }

    static readonly Angle FirstGoalOffset = Angle.FromRevolutions(0.025);

    // Mayday's sitting-tall leg posture, so the robot ends the test resting on its body with its legs folded.
    // This project does not reference Mayday, so the posture and the servo numbering are repeated here: each leg
    // has three consecutive ids, coxa, femur, tibia. The femur and tibia angles assume the servos' stored drive
    // mode is forward, as Mayday's driver leaves it.
    static Angle SittingTallAngleOf(int servoId) => (servoId % 3) switch
    {
        1 => Angle.FromRevolutions(0.0),
        2 => Angle.FromRevolutions(-0.25),
        _ => Angle.FromRevolutions(-0.11),
    };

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
