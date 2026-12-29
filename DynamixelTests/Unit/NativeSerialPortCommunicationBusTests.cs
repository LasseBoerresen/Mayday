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
        _port.Silence(_id);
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
        _port.Silence(_id);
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
        _port.Silence(_id);
        var bus = CreateBus();

        // When
        var read = () => bus.Read(_id, ControlRegister.PresentPosition);

        // Then
        read.Should().NotThrow();
    }

    [Fact]
    public void GivenActuatorDoesNotAnswer_WhenReadFromIt_ThenReturnsNoValue()
    {
        // Given
        // The SDK hands back 0 for a read that timed out, which would pass for a register value.
        _port.Silence(_id);
        var bus = CreateBus();

        // When
        var value = bus.Read(_id, ControlRegister.PresentPosition);

        // Then
        value.Should().BeNull();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1234u)]
    public void GivenActuatorAnswers_WhenReadFromIt_ThenReturnsItsValue(uint registerValue)
    {
        // Given
        _port.SetValue(_id, ControlRegister.PresentPosition, registerValue);
        var bus = CreateBus();

        // When
        var value = bus.Read(_id, ControlRegister.PresentPosition);

        // Then
        value.Should().Be(registerValue);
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
    public void GivenOneOfTwoActuatorsDoesNotAnswer_WhenGroupRead_ThenReturnsTheAnsweringActuatorsValue()
    {
        // Given
        // In the SDK, one silent actuator makes the whole group read fail: no actuator's data is available.
        Id silentId = new(2);
        _port.SetValue(_id, ControlRegister.PresentPosition, 1234);
        _port.Silence(silentId);
        var bus = CreateBus();

        // When
        var valuesById = bus.Read([_id, silentId], ControlRegister.PresentPosition);

        // Then
        valuesById.Should().Equal(new Dictionary<Id, uint> { [_id] = 1234 });
    }

    [Fact]
    public void GivenEveryActuatorAnswers_WhenGroupRead_ThenReturnsEveryValue()
    {
        // Given
        Id otherId = new(2);
        _port.SetValue(_id, ControlRegister.PresentPosition, 1234);
        _port.SetValue(otherId, ControlRegister.PresentPosition, 2345);
        var bus = CreateBus();

        // When
        var valuesById = bus.Read([_id, otherId], ControlRegister.PresentPosition);

        // Then
        valuesById.Should().Equal(new Dictionary<Id, uint> { [_id] = 1234, [otherId] = 2345 });
    }

    // The periodic driver loop passes no actuators until the first joint is registered.
    [Fact]
    public void GivenNoActuators_WhenGroupRead_ThenReturnsNoValuesAndSendsNothing()
    {
        // Given
        var bus = CreateBus();

        // When
        var valuesById = bus.Read([], ControlRegister.PresentPosition);

        // Then
        valuesById.Should().BeEmpty();
        _port.GroupReadsSent.Should().Be(0);
    }

    [Fact]
    public void GivenNoActuators_WhenGroupWrite_ThenSendsNothing()
    {
        // Given
        var bus = CreateBus();

        // When
        bus.Write(new Dictionary<Id, uint>(), ControlRegister.GoalPosition);

        // Then
        _port.GroupWritesSent.Should().Be(0);
    }

    [Fact]
    public void GivenOtherActuatorDoesNotAnswer_WhenPing_ThenReturnsTrue()
    {
        // Given
        _port.Silence(new Id(2));
        var bus = CreateBus();

        // When
        var answered = bus.Ping(_id);

        // Then
        answered.Should().BeTrue();
    }
}
