using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using RobotDomain.Time;
using TestSupport;
using UnitsNet;
using Xunit;
using MaydayTestObjectMother = MaydayTests.Integration.Domain.Base.TestObjectMother;

namespace MaydayTests.Integration.Domain.MotionPlanning;

[TestSubject(typeof(StepByStepLearningMaydayMotionPlanner))]
public class StepByStepLearningMaydayMotionPlannerTests
{
    [Fact]
    public void GivenNetworkPredictingOnePosture_WhenMoveTipPositions_ThenEveryLegTakesThePrediction()
    {
        // Given
        var structure = MaydayTestObjectMother.CreateEchoStructureWithDefaultMap();
        structure.SetPostureForAllLegs(Timed<MaydayLegPosture>.Passed(MaydayLegPosture.Standing));
        var predicted = MaydayLegPosture.FromRevolutions(0.0, 0.1, -0.2);
        var network = new ConstantNetwork(InverseLegKinematicsOutput.Create(predicted));
        var planner = new StepByStepLearningMaydayMotionPlanner(
            structure, network, TimeProvider.System, new RecordingFatalErrorHandler(), ReachBudget.Measured);
        var tipDeltas = MaydayStructureSet<Xyz>.FromSingle(new Xyz(0.01, 0, 0));

        // When
        planner.MoveTipPositions(Timed<MaydayStructureSet<Xyz>>.Passed(tipDeltas));

        // Then
        Assert.Equal(6, network.Inputs.Count);
        Assert.All(structure.GetPostures(), posture => AssertPostureEqual(predicted, posture));
    }

    // The prediction travels as sines and cosines, so the posture read back differs by float rounding.
    static void AssertPostureEqual(MaydayLegPosture expected, MaydayLegPosture actual)
    {
        var tolerance = Angle.FromRevolutions(1e-6);
        Assert.True(expected.CoxaAngle.Equals(actual.CoxaAngle, tolerance), $"coxa {actual.CoxaAngle}");
        Assert.True(expected.FemurAngle.Equals(actual.FemurAngle, tolerance), $"femur {actual.FemurAngle}");
        Assert.True(expected.TibiaAngle.Equals(actual.TibiaAngle, tolerance), $"tibia {actual.TibiaAngle}");
    }

    sealed class ConstantNetwork(InverseLegKinematicsOutput output) : InverseLegKinematicsNeuralNetwork
    {
        public List<InverseLegKinematicsInput> Inputs { get; } = [];

        public void Train(IEnumerable<InverseLegKinematicsInput> inputs, InverseLegKinematicsEvaluator evaluator) =>
            throw new NotSupportedException();

        public InverseLegKinematicsOutput Predict(InverseLegKinematicsInput input)
        {
            Inputs.Add(input);
            return output;
        }
    }
}
