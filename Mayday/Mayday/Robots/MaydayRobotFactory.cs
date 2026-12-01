using Dynamixel;
using RobotDomain.Time;
using Generic.Terminals;
using LanguageExt;
using Mayday.Behaviors;
using Mayday.DataAccess;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using Mayday.Robots.Base;

namespace Mayday.Robots;

public class MaydayRobotFactory(LegPostureByPositionMap LegPostureByPositionMap, FatalErrorHandler fatalErrorHandler)
{
    public Eff<MaydayRobot> CreateWithTerminalPostureBehaviorController(Terminal terminal, TimeProvider timeProvider) 
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(cts, timeProvider, fatalErrorHandler);
        
        return jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new TrackingMaydayMotionPlanner(
                structure, timeProvider, fatalErrorHandler, ReachBudget.Measured))
            .Map(motionPlanner => new TerminalPostureBehaviorController(motionPlanner, terminal, cts.Token, timeProvider))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));
    }

    public Eff<MaydayRobot> CreateWithBabyLegsBehaviorController(TimeProvider timeProvider)
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(cts, timeProvider, fatalErrorHandler);
        
        return jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new StepByStepLearningMaydayMotionPlanner(
                structure, 
                new InverseLegKinematicsNeuralNetwortTensorflowNetImpl(),
                timeProvider,
                fatalErrorHandler,
                ReachBudget.Measured))
            .Map(motionPlanner => new BabyLegsBehaviorController(motionPlanner, cts, timeProvider))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));
    }

    public Eff<MaydayRobot> CreateWithSwayBehavior(TimeProvider timeProvider)
    {
        CancellationTokenSource cts = new();
        var jointFactoryEff = DynamixelJointFactory.Create(cts, timeProvider, fatalErrorHandler);
        
        return jointFactoryEff
            .Map(jointFactory => new MaydayLegFactory(jointFactory, LegPostureByPositionMap))
            .Map(legFactory => new MaydayStructureFactory(legFactory).CreateDefault())
            .Map(structure => new TrackingMaydayMotionPlanner(
                structure, timeProvider, fatalErrorHandler, ReachBudget.Measured))
            .Map(motionPlanner => new SwayBehaviorController(motionPlanner, cts.Token, timeProvider, fatalErrorHandler))
            .Map(behaviorController => new MaydayRobot(behaviorController, cts));
    }
}
