using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning.Internal.Gait;

/// <summary>
/// Measures how fast the joints turn when a leg swings a full step, looked up in the robot's default posture map
/// at the tick resolution the planner commands, to find how short a swing can be. It prints the peaks beside the
/// headroom of the joint speed limit, and asserts that the longest swing stays within it, since the walking core
/// refuses a lift whose longest swing does not.
/// </summary>
/// <remarks>
/// On the default map a lookup snaps to the postures kept per cell and blends toward one neighbour, so the posture
/// moves in small jumps rather than smoothly, and front and rear swings rise past the top of their coverage. So a
/// longer swing lowers the peak less than its duration suggests.
/// </remarks>
[TestSubject(typeof(SwingPath))]
public class SwingJointSpeedTests(ITestOutputHelper output)
{
    static readonly WalkingParameters Parameters = WalkingParameters.Default;
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(50);
    static readonly double[] DurationsSeconds = [0.3, 0.4, 0.5, 0.8];

    [Fact]
    public void GivenFullStepAtEachFootprint_WhenSwungFor0_3To0_8Seconds_ThenTheLongestSwingTurnsSlowerThanTheShortest()
    {
        // Given
        var reach = new PostureMapLegReach(MaydayTestObjectMother.DefaultLegPostureByPositionMap);
        var limit = JointLimits.Defaults.SpeedMax * Parameters.JointSpeedHeadroom.DecimalFractions;

        // When
        var peaks = MaydayLegId.AllLegIds.ToDictionary(
            l => l,
            l => DurationsSeconds.ToDictionary(d => d, d => PeakJointSpeed(reach, l, TimeSpan.FromSeconds(d))));

        // Then
        WritePeaks(peaks, limit);
        var notSlower = peaks.Where(p => p.Value[0.8].Speed >= p.Value[0.3].Speed).ToList();
        Assert.True(
            notSlower.Count == 0,
            "0.8 s swings no slower than 0.3 s ones: "
            + string.Join(", ", notSlower.Select(p => $"{p.Key} {p.Value[0.8].Speed.RevolutionsPerSecond:F3} rev/s")));
    }

    [Fact]
    public void GivenFullStepAtEachFootprint_WhenSwungForTheLongestSwing_ThenNoJointTurnsFasterThanTheHeadroomOfTheLimit()
    {
        // Given
        var reach = new PostureMapLegReach(MaydayTestObjectMother.DefaultLegPostureByPositionMap);
        var limit = JointLimits.Defaults.SpeedMax * Parameters.JointSpeedHeadroom.DecimalFractions;

        // When
        var peaks = MaydayLegId.AllLegIds.ToDictionary(
            l => l, l => PeakJointSpeed(reach, l, Parameters.MaxSwingDuration));

        // Then
        var tooFast = peaks.Where(p => p.Value.Speed > limit).ToList();
        Assert.True(
            tooFast.Count == 0,
            $"Over {limit.RevolutionsPerSecond:F3} rev/s: "
            + string.Join(", ", tooFast.Select(p => $"{p.Key} {p.Value.Speed.RevolutionsPerSecond:F3} rev/s")));
    }

    // A full step forward, centred on the leg's footprint at the standing lean, sampled every tick; the joint that
    // turns fastest between two samples, and whether every sample was covered by the map.
    static (RotationalSpeed Speed, string Joint, bool Covered) PeakJointSpeed(
        LegReach reach, MaydayLegId legId, TimeSpan duration)
    {
        var footprint = Stance.GetFootprintInGroundFrameFor(legId, Motion.StandingStill.StanceRadius);
        var halfStep = new Xyz(Parameters.MaxStepLength / 2, Length.Zero, Length.Zero);
        var swing = SwingPath.Between(footprint - halfStep, footprint + halfStep, duration, Parameters);

        var tips = Enumerable.Range(0, (int)Math.Round(duration / Tick) + 1)
            .Select(i => InLegFrame(legId, swing.PositionAt(Tick * i)))
            .ToList();
        var postures = new List<MaydayLegPosture> { reach.PostureFor(legId, tips[0], MaydayLegPosture.Standing) };
        foreach (var tip in tips.Skip(1))
            postures.Add(reach.PostureFor(legId, tip, postures[^1]));

        var steps = postures.Zip(postures.Skip(1), (a, b) => new[]
        {
            (Turn: Turn(a.CoxaAngle, b.CoxaAngle), Joint: "coxa"),
            (Turn: Turn(a.FemurAngle, b.FemurAngle), Joint: "femur"),
            (Turn: Turn(a.TibiaAngle, b.TibiaAngle), Joint: "tibia"),
        }).SelectMany(s => s).ToList();
        var fastest = steps.MaxBy(s => s.Turn);

        return (
            RotationalSpeed.FromRevolutionsPerSecond(fastest.Turn / Tick.TotalSeconds),
            fastest.Joint,
            tips.All(t => reach.Covers(legId, t)));
    }

    static Xyz InLegFrame(MaydayLegId legId, Xyz groundPoint) =>
        (Transform.FromXyz(groundPoint) - Motion.StandingStill.Lean).Xyz.ViewedFrom(legId);

    // How far a joint turns between two angles, in revolutions, the short way round.
    static double Turn(Angle from, Angle to)
    {
        var turn = (to - from).Revolutions;
        return Math.Abs(turn - Math.Round(turn));
    }

    void WritePeaks(
        Dictionary<MaydayLegId, Dictionary<double, (RotationalSpeed Speed, string Joint, bool Covered)>> peaks,
        RotationalSpeed limit)
    {
        output.WriteLine(
            $"Peak joint speed of a {Parameters.MaxStepLength.Centimeters} cm step forward, "
            + $"{Parameters.LiftHeight.Centimeters} cm lift, sampled every {Tick.TotalMilliseconds} ms; "
            + $"headroom {limit.RevolutionsPerSecond:F3} rev/s of the joint speed limit "
            + $"{JointLimits.Defaults.SpeedMax.RevolutionsPerSecond} rev/s.");
        output.WriteLine("Leg         " + string.Join("", DurationsSeconds.Select(d => $"{d,8:F1} s{"",12}")));
        foreach (var (legId, byDuration) in peaks)
            output.WriteLine(
                $"{legId.Side,-5} {legId.SidePosition,-6}"
                + string.Join("", DurationsSeconds.Select(d => byDuration[d]).Select(p =>
                    $"{p.Speed.RevolutionsPerSecond,8:F3} rev/s {p.Joint,-5}{(p.Covered ? " " : "!")} ")));
        output.WriteLine("! marks a swing that left the map's coverage.");
    }
}
