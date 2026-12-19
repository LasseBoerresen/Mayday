using Generic;
using LanguageExt;
using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using UnitsNet;
using Duration = UnitsNet.Duration;

namespace Mayday.Domain.MotionPlanning;

/// <summary>
/// An experiment in learned inverse leg kinematics: a direct motion commander that moves tips by an offset with
/// postures a neural network predicts. <see cref="MoveTipPositions"/> blocks until the move should have settled.
/// </summary>
/// <param name="structure">The structure the commands move.</param>
/// <param name="planner">The robot's planner, which must be idle for a command to move the structure.</param>
/// <param name="neuralNetwork">Predicts the posture that moves a tip from where it is to where it should go.</param>
public class StepByStepLearningMaydayDirectMotionCommander(
        MaydayStructure structure,
        MaydayMotionPlanner planner,
        InverseLegKinematicsNeuralNetwork neuralNetwork)
    : DefaultMaydayDirectMotionCommander(structure, planner)
{

    /// <summary>
    /// Moves each tip by its offset with the postures the network predicts, then blocks the calling thread for 1 s
    /// while the legs settle. The network is not trained yet: the measured errors are computed and discarded.
    /// </summary>
    /// <exception cref="InvalidOperationException">The planner is not idle.</exception>
    public override void MoveTipPositions(Timed<MaydayStructureSet<Xyz>> tipDeltasTimed)
    {
        EnsurePlannerIsIdle();
        var inputsTimed = tipDeltasTimed.Map(tipDeltas => tipDeltas.Map(CreateInput));
        var expectedPositions = inputsTimed.Target.Map(i=> i.EndXyz);
        
        var outputsTimed = inputsTimed.Map(inputs => inputs.Map(neuralNetwork.Predict));

        SetPostures(outputsTimed);
        WaitForMovementToFinish();

        var actualPositions = Structure.GetPositionsOf(LinkName.Tip);

        var errors = CalculateErrors(expectedPositions, actualPositions);
        var trainingDataPoints = ToTrainingDataPoints(inputsTimed.Target, outputsTimed.Target, errors);
        // Just predicting for now, to get the model started.
        // Once it can predict random values, they we can start training 
        // _neuralNetwork.Train(trainingDataPoints);
    }
    
    // public void MoveTipPositionsBypassNN(MaydayStructureSet<Xyz> tipDeltas)
    // {
    //     var inputs = tipDeltas.Map(CreateInput);
    //     var expectedPositions = inputs.Map(i => i.EndXyz);
    //
    //     // hack to do small twitch movements, bypassing the untrained network. 
    //     var outputs = inputs.Map(i => i.StartPosture).Zip(tipDeltas)
    //         .Select(zip => new MaydayLegPosture(
    //             zip.First.CoxaAngle + Angle.FromRevolutions(zip.Second.X.Meters),
    //             zip.First.FemurAngle + Angle.FromRevolutions(zip.Second.Y.Meters),
    //             zip.First.TibiaAngle + Angle.FromRevolutions(zip.Second.Z.Meters)))
    //         .ToMaydayStructureSet();
    //         
    //     
    //     // var outputs = inputs.Map(_neuralNetwork.Predict);
    //     
    //     Console.WriteLine("outputs: \n" + outputs);
    //     Structure.SetPosture(MaydayStructurePosture.FromSet(outputs));
    //     // SetPostures(outputs);
    //     WaitForMovementToFinish();
    //
    //     var actualPositions = Structure.GetPositionsOf(LinkName.Tip);
    //
    //     var errors = CalculateErrors(expectedPositions, actualPositions);
    //     // var trainingDataPoints = ToTrainingDataPoints(inputs, outputs, errors);
    //     // Just predicting for now, to get the model started.
    //     // Once it can predict random values, they we can start training 
    //     // _neuralNetwork.Train(trainingDataPoints);
    // }

    static MaydayStructureSet<InverseLegKinematicsError> CalculateErrors(
        MaydayStructureSet<Xyz> expectedPositions, 
        MaydayStructureSet<Xyz> actualPositions)
    {
        return expectedPositions.Zip(actualPositions)
            .Map(zip => InverseLegKinematicsError.From(zip.Item1, zip.Item2))
            .ToMaydayStructureSet();
    }

    static IEnumerable<InverseLegKinematicsDataPoint> ToTrainingDataPoints(
        MaydayStructureSet<InverseLegKinematicsInput> inputs, 
        MaydayStructureSet<InverseLegKinematicsOutput> outputs, 
        MaydayStructureSet<InverseLegKinematicsError> errors)
    {
        return inputs.ToLegProperties()
            .ZipWithTwo(outputs.ToLegProperties(), errors.ToLegProperties())
            .Map(zip => new InverseLegKinematicsDataPoint(
                zip.Item1.Value, zip.Item2.Value, zip.Item3.Value));
    }

    void SetPostures(Timed<MaydayStructureSet<InverseLegKinematicsOutput>> outputsTimed)
    {
        Structure.SetPosture(outputsTimed.Map(
            outputs => MaydayStructurePosture.FromSet(outputs.Map(o => o.ToPosture()))));
    }

    static void WaitForMovementToFinish()
    {
        Thread.Sleep(TimeSpan.FromSeconds(1));
    }

    LegProperty<InverseLegKinematicsInput> CreateInput(LegProperty<Xyz> deltaXyzs)
    {
        return deltaXyzs.Map(
            deltaXyz => InverseLegKinematicsInput.Create(
                endXyz: Structure.GetPositionOf(LinkName.Tip, deltaXyzs.LegId) + deltaXyz,
                startXyz: Structure.GetPositionOf(LinkName.Tip, deltaXyzs.LegId),
                startPosture: Structure.GetPostureOf(deltaXyzs.LegId)));
    }
}