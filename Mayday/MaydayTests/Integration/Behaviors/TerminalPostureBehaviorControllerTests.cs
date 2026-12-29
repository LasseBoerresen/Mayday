using JetBrains.Annotations;
using Mayday.Behaviors;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

[TestSubject(typeof(TerminalPostureBehaviorController))]
public class TerminalPostureBehaviorControllerTests
{
    [Fact]
    public void GivenTerminalWithStandWide_WhenStartUntilInputEnds_ThenWakesStandsWideThenSleepsSitting()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new PostureRecordingCommander(structure);
        var terminal = new TestTerminal(new Queue<string>([nameof(PostureCommand.StandWide)]));
        SimulatedClock clock = new();
        var started = clock.GetUtcNow();
        var controller = new TerminalPostureBehaviorController(
            commander, structure, terminal, CancellationToken.None, clock);

        // When
        controller.Start();

        // Then
        Assert.Equal(
            [
                MaydayLegPosture.Sitting, MaydayLegPosture.SittingTall, MaydayLegPosture.Sitting, // wake-up
                MaydayLegPosture.StandingWide,
                MaydayLegPosture.Sitting, // sleep, as input ended
            ],
            commander.LegPostures);
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Sitting, posture));
        // It waited 1 s per posture on the clock it was given, not on the real one.
        Assert.Equal(TimeSpan.FromSeconds(5), clock.GetUtcNow() - started);
    }

    // Sets postures on the structure, like DefaultMaydayDirectMotionCommander, and records each leg posture set.
    sealed class PostureRecordingCommander(MaydayStructure structure) : MaydayDirectMotionCommander
    {
        // The planner is never started, so it stays idle.
        readonly DefaultMaydayDirectMotionCommander _inner =
            new(structure, MaydayTestObjectMother.CreatePlannerWithDefaultMap(structure, TimeProvider.System));

        public List<MaydayLegPosture> LegPostures { get; } = [];

        public void SetPosture(Timed<MaydayStructurePosture> postureTimed) => _inner.SetPosture(postureTimed);

        public void SetPosture(Timed<MaydayLegPosture> postureTimed)
        {
            LegPostures.Add(postureTimed.Target);
            _inner.SetPosture(postureTimed);
        }

        public void SetTipPositionsForLegs(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed) =>
            _inner.SetTipPositionsForLegs(tipPositionsTimed);

        public void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed) =>
            _inner.MoveTipPositions(tipDeltasTimed);
    }
}
