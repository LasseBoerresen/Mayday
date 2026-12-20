using AwesomeAssertions;
using Dynamixel;
using JetBrains.Annotations;
using Moq;
using Xunit;
using TestSupport;
using UnitsNet;
using RotationDirection = RobotDomain.Structures.RotationDirection;

namespace DynamixelTests.Unit;

[TestSubject(typeof(Driver))]
public class DriverTests
{
    readonly Mock<CommunicationBus> _communicationBusMock = new();
    readonly Id _id = new(1);
    readonly RotationalSpeed _velocityLimit = RotationalSpeed.FromRevolutionsPerSecond(0.5);

    public DriverTests()
    {
        _communicationBusMock.Setup(cb => cb.Ping(It.IsAny<Id>())).Returns(true);
    }

    public static TheoryData<TestInput> DataFor_GivenDriveMode_WhenInitializeWithRotationDirection_ThenWritesExpectedDriveMode()
    {
        // Drive Mode bit 0 is the direction (0 normal, 1 reverse). Bit 2 is the time-based profile and bit 3 torque on
        // by goal update; whatever the servo has stored there, the driver turns them off.
        return new()
        {
            new(Id: "0", DriveMode: 0b0000, RotationDirection: RotationDirection.Reverse, DriveModeExpected: 0b0001),
            new(Id: "1", DriveMode: 0b0001, RotationDirection: RotationDirection.Reverse, DriveModeExpected: 0b0001),
            new(Id: "2", DriveMode: 0b0100, RotationDirection: RotationDirection.Reverse, DriveModeExpected: 0b0001),
            new(Id: "3", DriveMode: 0b1101, RotationDirection: RotationDirection.Reverse, DriveModeExpected: 0b0001),
            new(Id: "4", DriveMode: 0b0000, RotationDirection: RotationDirection.Forward, DriveModeExpected: 0b0000),
            new(Id: "5", DriveMode: 0b0001, RotationDirection: RotationDirection.Forward, DriveModeExpected: 0b0000),
            new(Id: "6", DriveMode: 0b1101, RotationDirection: RotationDirection.Forward, DriveModeExpected: 0b0000),
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenDriveMode_WhenInitializeWithRotationDirection_ThenWritesExpectedDriveMode))]
    public void GivenDriveMode_WhenInitializeWithRotationDirection_ThenWritesExpectedDriveMode(TestInput input)
    {
        // Given
        _communicationBusMock
            .Setup(cb => cb.Read(_id, ControlRegister.DriveMode))
            .Returns(input.DriveMode);

        Driver driver = new(_communicationBusMock.Object, _velocityLimit);

        // When
        driver.Initialize(_id, input.RotationDirection);

        // Then
        _communicationBusMock.Verify(
            cb => cb.Write(_id, ControlRegister.DriveMode, input.DriveModeExpected),
            Times.Once,
            $"TestId: {input.Id}");
    }

    [Fact]
    public void GivenActuatorAnswersPing_WhenInitialize_ThenDoesNotReboot()
    {
        // Given
        Driver driver = new(_communicationBusMock.Object, _velocityLimit);

        // When
        driver.Initialize(_id, RotationDirection.Forward);

        // Then
        _communicationBusMock.Verify(cb => cb.Reboot(It.IsAny<Id>()), Times.Never);
    }

    [Fact]
    public void GivenActuatorAnswersPingButReportsHardwareError_WhenInitialize_ThenRebootsBeforeEnablingTorque()
    {
        // Given
        // A servo in failure mode (here overload, bit 5 of Hardware Error Status) still answers its ping; only the
        // register, or the alert bit in its status packets, shows the error. A reboot clears it.
        List<string> calls = [];
        _communicationBusMock
            .Setup(cb => cb.Ping(_id))
            .Callback(() => calls.Add("Ping"))
            .Returns(true);
        _communicationBusMock
            .Setup(cb => cb.Read(_id, ControlRegister.HardwareErrorStatus))
            .Returns(new Queue<uint>([0b0010_0000, 0]).Dequeue);
        _communicationBusMock
            .Setup(cb => cb.Reboot(_id))
            .Callback(() => calls.Add("Reboot"));
        _communicationBusMock
            .Setup(cb => cb.Write(_id, ControlRegister.TorqueEnable, 1u))
            .Callback(() => calls.Add("TorqueEnable"));

        Driver driver = new(_communicationBusMock.Object, _velocityLimit);

        // When
        driver.Initialize(_id, RotationDirection.Forward);

        // Then
        calls.Should().Equal("Ping", "Reboot", "Ping", "TorqueEnable");
    }

    [Fact]
    public void GivenActuatorAnswersOnlyAfterSecondPingAfterReboot_WhenInitialize_ThenRebootsAndPingsUntilAnswerBeforeEnablingTorque()
    {
        // Given
        List<string> calls = [];
        _communicationBusMock
            .Setup(cb => cb.Ping(_id))
            .Callback(() => calls.Add("Ping"))
            .Returns(new Queue<bool>([false, false, true]).Dequeue);
        _communicationBusMock
            .Setup(cb => cb.Reboot(_id))
            .Callback(() => calls.Add("Reboot"));
        _communicationBusMock
            .Setup(cb => cb.Write(_id, ControlRegister.TorqueEnable, 1u))
            .Callback(() => calls.Add("TorqueEnable"));

        Driver driver = new(_communicationBusMock.Object, _velocityLimit);

        // When
        driver.Initialize(_id, RotationDirection.Forward);

        // Then
        calls.Should().Equal("Ping", "Reboot", "Ping", "Ping", "TorqueEnable");
    }

    [Fact]
    public void GivenDriver_WhenInitialize_ThenWritesVelocityLimitAsProfileVelocity()
    {
        // Given
        // 0.3 rev/s is 78.6 velocity steps of 0.229 rpm, rounded up to 79.
        Driver driver = new(_communicationBusMock.Object, RotationalSpeed.FromRevolutionsPerSecond(0.3));

        // When
        driver.Initialize(_id, RotationDirection.Forward);

        // Then
        _communicationBusMock.Verify(cb => cb.Write(_id, ControlRegister.ProfileVelocity, 79u), Times.Once);
    }

    [Fact]
    public void GivenZeroVelocityLimit_WhenConstruct_ThenThrows()
    {
        // When
        var construct = () => new Driver(_communicationBusMock.Object, RotationalSpeed.Zero);

        // Then
        construct.Should().Throw<ArgumentOutOfRangeException>();
    }

    public static TheoryData<PositionReadInput> DataFor_GivenFirstReadIsNotAnsweredWithAPosition_WhenReadPosition_ThenReturnsTheAngleOfTheNextRead()
    {
        return new()
        {
            new(Id: "goal, no answer", Register: ControlRegister.GoalPosition, FirstAnswer: null),
            new(Id: "goal, not a position", Register: ControlRegister.GoalPosition, FirstAnswer: 0x5FF0D941),
            new(Id: "goal, one above the highest step", Register: ControlRegister.GoalPosition, FirstAnswer: 4096),
            new(Id: "measured, no answer", Register: ControlRegister.PresentPosition, FirstAnswer: null),
            new(Id: "measured, not a position", Register: ControlRegister.PresentPosition, FirstAnswer: 0x5FF0D941),
        };
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenFirstReadIsNotAnsweredWithAPosition_WhenReadPosition_ThenReturnsTheAngleOfTheNextRead))]
    public void GivenFirstReadIsNotAnsweredWithAPosition_WhenReadPosition_ThenReturnsTheAngleOfTheNextRead(
        PositionReadInput input)
    {
        // Given
        var positionSteps = StepAngle.StepCenter + 100;
        _communicationBusMock
            .Setup(cb => cb.Read(_id, input.Register))
            .Returns(new Queue<uint?>([input.FirstAnswer, positionSteps]).Dequeue);
        Driver driver = new(_communicationBusMock.Object, _velocityLimit);

        // When
        var angle = ReadPosition(driver, input.Register);

        // Then
        angle.Should().Be(StepAngle.ToAngle(positionSteps), $"TestId: {input.Id}");
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenFirstReadIsNotAnsweredWithAPosition_WhenReadPosition_ThenReturnsTheAngleOfTheNextRead))]
    public void GivenNoReadIsAnsweredWithAPosition_WhenReadPosition_ThenThrowsAfterThreeReads(PositionReadInput input)
    {
        // Given
        _communicationBusMock.Setup(cb => cb.Read(_id, input.Register)).Returns(input.FirstAnswer);
        Driver driver = new(_communicationBusMock.Object, _velocityLimit);

        // When
        var read = () => ReadPosition(driver, input.Register);

        // Then
        read.Should().Throw<IOException>($"TestId: {input.Id}");
        _communicationBusMock.Verify(cb => cb.Read(_id, input.Register), Times.Exactly(3), $"TestId: {input.Id}");
    }

    Angle ReadPosition(Driver driver, ControlRegister register) =>
        register == ControlRegister.GoalPosition ? driver.ReadAngleGoal(_id) : driver.ReadAngle(_id);

    [Fact]
    public void GivenGroupReadHoldsAValueThatIsNotAPosition_WhenReadAngles_ThenLeavesThatActuatorOut()
    {
        // Given
        Id otherId = new(2);
        var positionSteps = StepAngle.StepCenter + 100;
        _communicationBusMock
            .Setup(cb => cb.Read(It.IsAny<IEnumerable<Id>>(), ControlRegister.PresentPosition))
            .Returns(new Dictionary<Id, uint> { [_id] = positionSteps, [otherId] = 0x5FF0D941 });
        Driver driver = new(_communicationBusMock.Object, _velocityLimit);

        // When
        var anglesById = driver.ReadAngles([_id, otherId]);

        // Then
        anglesById.Should().ContainSingle();
        anglesById[_id].Should().Be(StepAngle.ToAngle(positionSteps));
    }

    public record PositionReadInput(TestId Id, ControlRegister Register, uint? FirstAnswer);

    public record TestInput(
        TestId Id,
        uint DriveMode,
        RotationDirection RotationDirection,
        uint DriveModeExpected);
}
