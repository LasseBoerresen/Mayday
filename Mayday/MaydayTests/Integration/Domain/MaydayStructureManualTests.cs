using Dynamixel;
using LanguageExt;
using Mayday.Domain;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain;

/// <summary>
/// Moves the real Mayday and asks the person watching whether it moved as expected.
/// </summary>
public class MaydayStructureManualTests(ITestOutputHelper output)
{
    static readonly TimeProvider TimeProvider = TimeProvider.System;
    static readonly TimeSpan MoveDuration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);
    // One window for every test in the class; each test's verifier writes the answers to that test's output.
    static readonly ConsoleWindowHumanPrompt Prompt = new(timeout: TimeSpan.FromMinutes(10));
    readonly HumanVerifier _human = new(Prompt, output);

    [ManualRobotFact]
    public void GivenSittingTallRobot_WhenMoveAllTipsForward5cm_ThenAllTipsMoveForward()
    {
        // Given
        using CancellationTokenSource cts = new();
        using var jointFactory = DynamixelJointFactory
            .Create(JointLimits.Defaults.SpeedMax, cts, TimeProvider, new FailFastFatalErrorHandler())
            .RunUnsafe();
        var structure = new MaydayStructureFactory(
                new MaydayLegFactory(jointFactory, MaydayTestObjectMother.DefaultLegPostureByPositionMap))
            .CreateDefault();

        // A failed assertion or an unanswered prompt still sits the robot down before the joints are released.
        try
        {
            // From Sitting, the posture map has no posture for the rear legs' forward targets, which pull their tips
            // in towards the body, so they would silently keep their posture. From SittingTall all six are mapped.
            MoveAndSettle(() => structure.SetPostureForAllLegs(
                TimeProvider.ScheduleIn(MaydayLegPosture.SittingTall, MoveDuration)));

            _human.Confirm(
                "Is Mayday sitting tall, with all six legs pointing straight out from the body?",
                "Precondition: Mayday did not sit tall with straight legs.");

            // When
            // Larger moves fold the rear legs so far that the femur motor hits the body on the robot.
            var forward5Cm = Xyz.Zero with { X = Length.FromCentimeters(5) };
            MoveAndSettle(() => structure.MoveTipsBy(TimeProvider.ScheduleIn(forward5Cm, MoveDuration)));

            // Then
            _human.Confirm(
                "Did all six leg tips move about 5 cm forward, towards Mayday's front?",
                "The person watching saw a leg tip that did not move forward.");
        }
        finally
        {
            MoveAndSettle(() => structure.SetPostureForAllLegs(
                TimeProvider.ScheduleIn(MaydayLegPosture.Sitting, MoveDuration)));
            cts.Cancel();
        }
    }

    static void MoveAndSettle(Action move)
    {
        move();
        Thread.Sleep(MoveDuration + SettleTime);
    }
}
