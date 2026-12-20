using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Guards how hard the femurs and tibias work to hold Mayday up when it stands still: at the default stance, on echo
/// joints posed by the default posture map, the lever the body's weight has on each joint stays short.
/// </summary>
[TestSubject(typeof(Stance))]
public class StanceLeverTests(ITestOutputHelper output)
{
    // MAY-167: at a 0.2675 m stance, 0.08 m tall, the femurs held the weight on levers of about 0.13 m and the servos
    // failed while standing still. The default stance's longest lever is about 0.08 m, on the centre femurs.
    static readonly Length LongestLever = Length.FromMeters(0.09);

    public record TestInput(TestId Id, MaydayLegId LegId);

    public static TheoryData<TestInput> DataForEachLeg()
    {
        var data = new TheoryData<TestInput>();
        foreach (var legId in MaydayLegId.AllLegIds)
            data.Add(new(new TestId(legId.ToString()), legId));
        return data;
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenDefaultStance_WhenStandingStill_ThenNoFemurOrTibiaHoldsTheWeightOnALeverOver0_09Meters(
        TestInput input)
    {
        // Given
        var leg = MaydayTestObjectMother.CreateEchoLegWithDefaultMap(input.LegId);
        var tip = Stance.GetTipPositionInThoraxFrameFor(input.LegId, Motion.StandingStill).ViewedFrom(input.LegId);
        var posture = MaydayTestObjectMother.DefaultLegPostureByPositionMap.GetFor(tip, MaydayLegPosture.StandingWide);

        // When
        var femurLever = LeverOf(leg, posture, (p, d) => p with { FemurAngle = p.FemurAngle + d });
        var tibiaLever = LeverOf(leg, posture, (p, d) => p with { TibiaAngle = p.TibiaAngle + d });

        // Then
        output.WriteLine(
            $"{input.LegId}: posture {posture}, femur lever {femurLever.Meters:F3} m, tibia lever {tibiaLever.Meters:F3} m");
        Assert.True(
            femurLever <= LongestLever && tibiaLever <= LongestLever,
            $"Femur lever {femurLever.Meters:F3} m, tibia lever {tibiaLever.Meters:F3} m; longest allowed "
            + $"{LongestLever.Meters:F3} m");
    }

    // The joint's torque per newton of weight on the tip, by virtual work: how far the tip rises per radian the joint
    // turns. The absolute value, since the weight loads the joint either way.
    static Length LeverOf(MaydayLeg leg, MaydayLegPosture posture, Func<MaydayLegPosture, Angle, MaydayLegPosture> turn)
    {
        var step = Angle.FromRadians(1e-4);
        var above = TipZAt(leg, turn(posture, step));
        var below = TipZAt(leg, turn(posture, -step));
        return Length.FromMeters(Math.Abs((above - below).Meters / (2 * step.Radians)));
    }

    static Length TipZAt(MaydayLeg leg, MaydayLegPosture posture)
    {
        leg.SetPosture(Timed<MaydayLegPosture>.Passed(posture));
        return leg.GetTipPosition().Z;
    }
}
