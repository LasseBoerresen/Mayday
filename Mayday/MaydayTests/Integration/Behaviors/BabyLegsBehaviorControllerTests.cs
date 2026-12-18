using JetBrains.Annotations;
using Mayday.Behaviors;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Time;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Behaviors;

[TestSubject(typeof(BabyLegsBehaviorController))]
public class BabyLegsBehaviorControllerTests
{
    [Fact]
    public void GivenEchoStructure_WhenStartUntilTheFirstKick_ThenLegsAreNeutralAndEveryTipIsKickedAtMostTwoCentimetres()
    {
        // Given
        using CancellationTokenSource cts = new();
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        var commander = new KickRecordingCommander(structure, cts);
        var controller = new BabyLegsBehaviorController(commander, cts, TimeProvider.System);

        // When
        controller.Start();

        // Then
        Assert.All(structure.GetPostures(), posture => Assert.Equal(MaydayLegPosture.Neutral, posture));
        var kick = Assert.Single(commander.Kicks);
        Assert.All(kick, delta =>
        {
            Assert.InRange(Math.Abs(delta.X.Meters), 0, 0.02);
            Assert.InRange(Math.Abs(delta.Y.Meters), 0, 0.02);
            Assert.InRange(Math.Abs(delta.Z.Meters), 0, 0.02);
        });
    }

    // Records each kick and stops the behavior after the first.
    sealed class KickRecordingCommander(MaydayStructure structure, CancellationTokenSource cts)
        : DefaultMaydayDirectMotionCommander(structure)
    {
        public List<MaydayStructureSet<Xyz>> Kicks { get; } = [];

        public override void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed)
        {
            Kicks.Add(tipDeltasTimed.Target);
            cts.Cancel();
        }
    }
}
