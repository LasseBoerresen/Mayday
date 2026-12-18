using Dynamixel;
using RobotDomain.Time;
using EllieMain;
using EllieMain.Base;
using EllieMain.Behaviors;
using EllieMain.MotionPlanning;
using EllieMain.Structures;
using Generic.Terminals;
using LanguageExt;
using LanguageExt.Sys.Live;
using RobotDomain.Motion;

Main()
    .Run(Runtime.New())
    .ThrowIfFail();

return;

Eff<Runtime, Unit> Main()
{
    // var timeProvider = TimeProvider.System;

    return CreateEllieEff<Runtime>()
        .Map(ellie => ellie.Start());
}

Eff<Ellie> CreateEllieEff<RT>()
{
    var communicationBusEff = NativeSerialPortCommunicationBus.CreateInitialized();
    
    return communicationBusEff.Map(CreateEllie);
} 

Ellie CreateEllie(CommunicationBus communicationBus)
{
    CancellationTokenSource cts = new();

    // TODO Replace with Language.Ext.Runtime.Console to be more safe
    SystemTerminal terminal = new();
    // TODO replace with Language.Ext.Runtime.TimeProvider to be more safe
    var timeProvider = TimeProvider.System;
    
    // Mayday's joint speed limit, which Ellie had through the shared driver; not yet measured on Ellie.
    Dynamixel.Driver driver = new(communicationBus, UnitsNet.RotationalSpeed.FromRevolutionsPerSecond(0.5));
    PeriodicallyBatchedWheelDriver wheelDriver = new(driver);
    DefaultEllieStructure structure = new(wheelDriver);
    
    ArticulatedSteeringEllieMotionPlanner ellieMotionPlanner = new(structure, timeProvider, new FailFastFatalErrorHandler());
    
    TerminalMovementBehaviorController behaviorController = new(
        ellieMotionPlanner, 
        terminal,
        timeProvider,
        cts.Token);

    EllieFactory ellieFactory = new(behaviorController, cts);
    
    return ellieFactory.CreateDefault();
}