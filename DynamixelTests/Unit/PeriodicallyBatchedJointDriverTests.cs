using AwesomeAssertions;
using Dynamixel;
using TestSupport;
using JetBrains.Annotations;
using Moq;
using RobotDomain.Motion;
using RobotDomain.Structures;
using RobotDomain.Time;
using UnitsNet;
using Xunit;
using RotationDirection = RobotDomain.Structures.RotationDirection;

namespace DynamixelTests.Unit;

[TestSubject(typeof(PeriodicallyBatchedJointDriver))]
public class PeriodicallyBatchedJointDriverTests : IDisposable
{
    readonly Mock<CommunicationBus> _communicationBusMock = new();
    readonly PeriodicallyBatchedJointDriver _JointDriver;
    readonly JointId _id = new(1);
    readonly TimeProvider _timeProvider = TimeProvider.System;
    readonly TimeSpan _updatePeriod = TimeSpan.FromMilliseconds(1);
    readonly RecordingFatalErrorHandler _fatalErrorHandler = new();
    readonly RotationalSpeed _velocityLimit = RotationalSpeed.FromRevolutionsPerSecond(0.5);

    public PeriodicallyBatchedJointDriverTests()
    {
        _communicationBusMock.Setup(pa => pa.Ping(It.IsAny<Id>())).Returns(true);

        // The periodic update loop starts in the driver constructor and reads angles every period. An unconfigured
        // mock returns null for this dictionary, which throws on the scheduler thread and fail-fasts the test host.
        _communicationBusMock
            .Setup(pa => pa.Read(It.IsAny<IEnumerable<Id>>(), It.IsAny<ControlRegister>()))
            .Returns(new Dictionary<Id, uint>());

        // Initialize reads the joint's present and goal position. Report the center step, so the joint rests at zero
        // angle instead of at Moq's default of step 0, which is -0.5 revolutions.
        _communicationBusMock
            .Setup(pa => pa.Read(It.IsAny<Id>(), It.IsAny<ControlRegister>()))
            .Returns(StepAngle.StepCenter);

        // No hardware error, or Initialize would reboot the actuator.
        _communicationBusMock
            .Setup(pa => pa.Read(It.IsAny<Id>(), ControlRegister.HardwareErrorStatus))
            .Returns(0u);

        Driver driver = new(_communicationBusMock.Object, _velocityLimit);
        JointStateCacheDictImpl jointStateCache = new();
        
        _JointDriver = new PeriodicallyBatchedJointDriver(
            driver,
            jointStateCache, 
            new CancellationTokenSource(),
            _timeProvider,
            _fatalErrorHandler,
            _updatePeriod);
    }

    /// <summary>
    /// The scenario that used to end the whole test host: the bus fails while the driver's loop is running. The
    /// error now reaches the injected handler, and the test sees it as an ordinary assertion.
    /// </summary>
    [Fact]
    void GivenBusReadThrows_WhenDriverRuns_ThenFatalErrorHandlerReceivesTheException()
    {
        // Given
        var failure = new IOException("the bus failed");
        Mock<CommunicationBus> failingBusMock = new();
        failingBusMock
            .Setup(pa => pa.Read(It.IsAny<IEnumerable<Id>>(), It.IsAny<ControlRegister>()))
            .Throws(failure);
        RecordingFatalErrorHandler fatalErrorHandler = new();

        // When
        using PeriodicallyBatchedJointDriver driver = new(
            new Driver(failingBusMock.Object, _velocityLimit),
            new JointStateCacheDictImpl(),
            new CancellationTokenSource(),
            _timeProvider,
            fatalErrorHandler,
            _updatePeriod);
        
        SpinWait.SpinUntil(() => fatalErrorHandler.Exceptions.Count >= 1, TimeSpan.FromSeconds(10));

        // Then
        Assert.Contains(failure, fatalErrorHandler.Exceptions);
    }

    /// <summary>
    /// MAY-110: one actuator that stops answering, on the native bus, must not stop the robot. The loop keeps measuring
    /// the others and writing goals, and nothing reaches the fatal error handler.
    /// </summary>
    [Fact]
    void GivenActuatorStopsAnsweringOnNativeBus_WhenDriverRuns_ThenKeepsMeasuringTheOtherAndWritingGoals()
    {
        // Given
        FakeDynamixelPort port = new();
        var answeringId = Id.FromBase(_id);
        RecordingFatalErrorHandler fatalErrorHandler = new();
        using PeriodicallyBatchedJointDriver driver = new(
            new Driver(new NativeSerialPortCommunicationBus(port), _velocityLimit),
            new JointStateCacheDictImpl(),
            new CancellationTokenSource(),
            _timeProvider,
            fatalErrorHandler,
            _updatePeriod);
        JointId silentId = new(2);
        driver.Initialize(_id, RotationDirection.Forward);
        driver.Initialize(silentId, RotationDirection.Forward);

        // When
        port.Silence(Id.FromBase(silentId));
        var goalWritesWhenSilenced = port.GroupWritesSent;
        var movedSteps = StepAngle.StepCenter + 100;
        port.SetValue(answeringId, ControlRegister.PresentPosition, movedSteps);

        // Then
        var expectedAngle = StepAngle.ToAngle(movedSteps);
        var kept = SpinWait.SpinUntil(
            () => (port.GroupWritesSent >= goalWritesWhenSilenced + 10 && driver.GetState(_id).Angle.Equals(expectedAngle, Angle.FromDegrees(0.01)))
                  || fatalErrorHandler.Exceptions.Count > 0,
            TimeSpan.FromSeconds(5));
        fatalErrorHandler.Exceptions.Should().BeEmpty();
        kept.Should().BeTrue("the loop should keep measuring the answering joint and writing goals");
    }

    public static TheoryData<LateAnswerInput> DataFor_GivenAnswerArrivesLateOnNativeBus_WhenInitialize_ThenJointGoalIsTheActuatorsGoalPosition()
    {
        return new()
        {
            // The pre-push crash of 2026-12-20: the read of the goal position took the late answer to the temperature
            // read for its own, and the SDK built the goal 392,973 rev from it.
            new(Id: "temperature", LateRegister: ControlRegister.PresentTemperature),
            // The read of the goal position itself times out, and the SDK hands back 0, which is -0.5 rev.
            new(Id: "goal position", LateRegister: ControlRegister.GoalPosition),
        };
    }

    /// <summary>
    /// A status packet that arrives after its read has timed out is read by the next transfer with that actuator.
    /// Whatever the bus then hands back for the goal position, the joint must start with the actuator's real goal,
    /// because the loop sends the joint's goal straight back to the actuator.
    /// </summary>
    [Theory]
    [MemberData(nameof(DataFor_GivenAnswerArrivesLateOnNativeBus_WhenInitialize_ThenJointGoalIsTheActuatorsGoalPosition))]
    void GivenAnswerArrivesLateOnNativeBus_WhenInitialize_ThenJointGoalIsTheActuatorsGoalPosition(LateAnswerInput input)
    {
        // Given
        // The values of the crash: joint 15 at 65 degrees Celsius under 0.3 % load.
        JointId jointId = new(15);
        var id = Id.FromBase(jointId);
        var goalSteps = StepAngle.StepCenter + 100;
        FakeDynamixelPort port = new();
        port.SetValue(id, ControlRegister.PresentPosition, goalSteps);
        port.SetValue(id, ControlRegister.PresentLoad, 3);
        port.SetValue(id, ControlRegister.PresentTemperature, 65);
        port.SetValue(id, ControlRegister.GoalPosition, goalSteps);
        port.AnswerLate(id, input.LateRegister);
        RecordingFatalErrorHandler fatalErrorHandler = new();
        using PeriodicallyBatchedJointDriver driver = new(
            new Driver(new NativeSerialPortCommunicationBus(port), _velocityLimit),
            new JointStateCacheDictImpl(),
            new CancellationTokenSource(),
            _timeProvider,
            fatalErrorHandler,
            _updatePeriod);

        // When
        driver.Initialize(jointId, RotationDirection.Forward);

        // Then
        var goalWritesWhenInitialized = port.GroupWritesSent;
        SpinWait.SpinUntil(
            () => port.GroupWritesSent >= goalWritesWhenInitialized + 10 || fatalErrorHandler.Exceptions.Count > 0,
            TimeSpan.FromSeconds(5));
        fatalErrorHandler.Exceptions.Should().BeEmpty($"TestId: {input.Id}");
        driver.GetState(jointId).AngleGoal.Target.Should().Be(StepAngle.ToAngle(goalSteps), $"TestId: {input.Id}");
        port.GroupWritesSent.Should().BeGreaterThanOrEqualTo(goalWritesWhenInitialized + 10, $"TestId: {input.Id}");
    }

    public record LateAnswerInput(TestId Id, ControlRegister LateRegister);

    // The driver runs a periodic update loop from construction. Stop it, or it outlives the test and can fail-fast
    // the whole test host long after this test has finished.
    public void Dispose()
    {
        _JointDriver.Dispose();
    }

    [Fact]
    void GivenInitializedJoint_WhenSetGoalAngle_ThenBatchWriteContainsStepsForThatJoint()
    {
        // Given
        // A goal other than zero: the joint's initial goal is already the center step, so a zero goal could not
        // be told apart from the goal the joint started with.
        var goalAngle = Angle.FromDegrees(30);
        var expectedSteps = StepAngle.ToSteps(goalAngle);
        var id = Id.FromBase(_id);
        _JointDriver.Initialize(_id, RotationDirection.Forward);

        // When
        _JointDriver.SetGoalAngleFor(_id, Timed<Angle>.Passed(goalAngle));

        // Then
        // Goals are written from the periodic loop, so wait for the write instead of verifying immediately. The
        // loop repeats the write every period, hence "eventually", not "once".
        var written = SpinWait.SpinUntil(
            () => GoalPositionBatches().Any(batch => batch.TryGetValue(id, out var steps) && steps == expectedSteps),
            TimeSpan.FromSeconds(1));
        Assert.True(written, $"No goal position batch with step {expectedSteps} for joint {_id} reached the bus.");
    }

    IEnumerable<IReadOnlyDictionary<Id, uint>> GoalPositionBatches()
    {
        return _communicationBusMock.Invocations
            .Where(i => i.Method.Name == nameof(CommunicationBus.Write)
                        && i.Arguments is [IReadOnlyDictionary<Id, uint>, ControlRegister cr]
                        && cr.Equals(ControlRegister.GoalPosition))
            .Select(i => (IReadOnlyDictionary<Id, uint>)i.Arguments[0])
            .ToList();
    }
    
    [Fact]
    void Given_WhenInitialize_ThenCallsCommunicationBusTorqueEnableWithValue1()
    {
        // When
        _JointDriver.Initialize(_id, RotationDirection.Forward);

        // Then
        _communicationBusMock.Verify(
            pa => pa.Write(Id.FromBase(_id), ControlRegister.TorqueEnable, Convert.ToUInt32(true)), 
            Times.Once);
    }
    
    [Fact]
    void Given_WhenInitialize_ThenCallsCommunicationBusWriteVelocityLimit()
    {
        // When
        _JointDriver.Initialize(_id, RotationDirection.Forward);

        // Then
        _communicationBusMock.Verify(
            pa => pa.Write(Id.FromBase(_id), ControlRegister.ProfileVelocity, It.IsAny<uint>()), 
            Times.Once);
    }
}
