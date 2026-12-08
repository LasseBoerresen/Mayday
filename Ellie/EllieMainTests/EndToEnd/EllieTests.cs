using AwesomeAssertions;
using EllieMain;
using EllieMain.Behaviors;
using EllieMain.MotionPlanning;
using EllieMain.Structures;
using Generic.Terminals;
using Moq;
using RobotDomain.Motion;
using RobotDomain.Structures;
using TestSupport;
using UnitsNet;

namespace EllieMainTests.EndToEnd;

/// <summary>
/// Tests which drive the main high level operations of ellie, only mocking
/// that which cannot feasibly be run without the real robot connected. 
/// </summary>
public class EllieTests
{
    readonly TestTerminal _terminal = new([]);
    readonly Mock<ActuatorDriver> _actuatorDriverMock = new();

    EllieFactory EllieFactory
    {
        get
        {
            TimeProvider timeProvider = TimeProvider.System;
            CancellationTokenSource cts = new();
            PeriodicallyBatchedWheelDriver wheelDriver = new(_actuatorDriverMock.Object);
            DefaultEllieStructure structure = new(wheelDriver);
            
            var motionPlanner = new ArticulatedSteeringEllieMotionPlanner(structure, timeProvider, new RecordingFatalErrorHandler());
            
            var behaviorController = new TerminalMovementBehaviorController(
                motionPlanner, 
                _terminal, 
                timeProvider, 
                cts.Token);
            
            return new EllieFactory(behaviorController, cts);
        }
    }

    [Fact]
    public void WhenCreateDefaultEllie__ThenIsNotNull()
    {
        // When 
        var actualEllie = EllieFactory.CreateDefault(); 
        
        // Then
        actualEllie.Should().NotBeNull();
    }
    
    [Fact]
    [Quarantine("MAY-120: Ellie's startup is work in progress; nothing calls EllieStructure.Start, so no wheel is initialized.")]
    public async Task WhenStartEllie__ThenAllWheelsAreInitializedOnce()
    {
        // Given
        var ellie = EllieFactory.CreateDefault();

        // When 
        await ellie.StartWaitActWaitStopWait(waitTime: TimeSpan.FromSeconds(1));
        
        // Then
        VerifyWheelInit(WheelId.FrontLeft, RotationDirection.Reverse);
        VerifyWheelInit(WheelId.FrontRight, RotationDirection.Forward);

        void VerifyWheelInit(WheelId wheelId, RotationDirection rotationDirection)
        {
            _actuatorDriverMock.Verify(
                ad => ad.Initialize(wheelId, rotationDirection),
                Times.Once);
        }
    }

    // [Fact]
    // public void WhenStartEllie__ThenArticulationJointIsInitializedOnce()
    // {
    //     // Given
    //     var ellie = EllieFactory.CreateDefault();
    //
    //     // When 
    //     ellie.Start();
    //     Thread.Sleep(TimeSpan.FromSeconds(1));
    //
    //     // Then
    //     wheelControllerMock.Verify(
    //         wc => wc.Initialize(
    //             It.Is<WheelId>(id => id == wheelId),
    //             It.IsAny<RobotDomain.Structures.RotationDirection>()),
    //         Times.Once);
    // }
    
    [Fact]
    [Quarantine("MAY-120: Ellie's driving is work in progress; the motion planner and PeriodicallyBatchedWheelDriver.RotateAt throw NotImplementedException.")]
    public async Task GivenNewlyStartedEllie__WhenSendAccelerateForwardMovementCommand__ThenAllWheelsSetToNonZeroForwardMotion()
    {
        // Given
        var ellie = EllieFactory.CreateDefault();
        
        // Prepare first input to be AccelerateForward
        _terminal.InputLine(nameof(MovementCommand.AccelerateForward));
        
        // When
        await ellie.StartWaitActWaitStopWait(waitTime: TimeSpan.FromSeconds(1));
        
        // Then
        _actuatorDriverMock.Verify(
            ad => ad.RotateAt(
                WheelId.FrontLeft,
                It.Is<RotationalSpeed>(rs => rs > RotationalSpeed.Zero)), 
            Times.AtLeastOnce);
            
        _actuatorDriverMock.Verify(
            ad => ad.RotateAt(
                    WheelId.FrontRight,
                    It.Is<RotationalSpeed>(rs => rs > RotationalSpeed.Zero)), 
            Times.AtLeastOnce);
    }
}
