using AwesomeAssertions;
using Dynamixel;
using JetBrains.Annotations;
using Xunit;

namespace DynamixelTests.Unit;

[TestSubject(typeof(NativeSerialPortCommunicationBus))]
public class NativeSerialPortCommunicationBusTests
{
    readonly FakeDynamixelPort _port = new();
    readonly Id _id = new(1);

    NativeSerialPortCommunicationBus CreateBus() => new(_port);

    [Fact]
    public void GivenActuatorDoesNotAnswer_WhenPing_ThenReturnsFalse()
    {
        // Given
        _port.SilentIds.Add(_id);
        var bus = CreateBus();

        // When
        var answered = bus.Ping(_id);

        // Then
        answered.Should().BeFalse();
    }

    [Fact]
    public void GivenActuatorAnswers_WhenPing_ThenReturnsTrue()
    {
        // Given
        var bus = CreateBus();

        // When
        var answered = bus.Ping(_id);

        // Then
        answered.Should().BeTrue();
    }

    [Fact]
    public void GivenActuatorAnswersWithHardwareAlert_WhenPing_ThenReturnsTrue()
    {
        // Given
        // Bit 7 of the status packet's error byte is the hardware alert: the actuator answered, but has an error.
        _port.RxPacketErrorOfAnswers = 0b1000_0000;
        var bus = CreateBus();

        // When
        var answered = bus.Ping(_id);

        // Then
        answered.Should().BeTrue();
    }

    [Fact]
    public void GivenActuatorDoesNotAnswer_WhenWriteToIt_ThenDoesNotThrow()
    {
        // Given
        _port.SilentIds.Add(_id);
        var bus = CreateBus();

        // When
        var write = () => bus.Write(_id, ControlRegister.TorqueEnable, 1);

        // Then
        write.Should().NotThrow();
    }

    [Fact]
    public void GivenActuatorDoesNotAnswer_WhenReadFromIt_ThenDoesNotThrow()
    {
        // Given
        _port.SilentIds.Add(_id);
        var bus = CreateBus();

        // When
        var read = () => bus.Read(_id, ControlRegister.PresentPosition);

        // Then
        read.Should().NotThrow();
    }

    [Fact]
    public void GivenActuatorAnswersWithHardwareAlert_WhenGroupWriteGoalPositions_ThenDoesNotThrow()
    {
        // Given
        _port.RxPacketErrorOfAnswers = 0b1000_0000;
        var bus = CreateBus();

        // When
        var write = () => bus.Write(
            new Dictionary<Id, uint> { [_id] = StepAngle.StepCenter, [new Id(2)] = StepAngle.StepCenter },
            ControlRegister.GoalPosition);

        // Then
        write.Should().NotThrow();
    }

    [Fact]
    public void GivenOtherActuatorDoesNotAnswer_WhenPing_ThenReturnsTrue()
    {
        // Given
        _port.SilentIds.Add(new Id(2));
        var bus = CreateBus();

        // When
        var answered = bus.Ping(_id);

        // Then
        answered.Should().BeTrue();
    }
}
