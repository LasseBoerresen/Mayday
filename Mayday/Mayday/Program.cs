using LanguageExt;
using RobotDomain.Time;
using LanguageExt.Common;
using LanguageExt.Sys.Live;
using Generic.Terminals;
using Mayday;
using Mayday.DataAccess;
using Mayday.Robots;
using Mayday.Robots.Base;

var robot = CreateRobotEff<Runtime>(TimeProvider.System)
    .Run()
    .ThrowIfFail();

// The first Ctrl+C stops gracefully, within 2 s; a second one, during that wait, cancels the robot's loops at once.
var ctrlCPressed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    if (!ctrlCPressed.TrySetResult())
        robot.StopNow();
};

var startTask = Task.Run(robot.Start);
if (await Task.WhenAny(startTask, ctrlCPressed.Task) == ctrlCPressed.Task)
{
    await robot.StopAsync(TimeSpan.FromSeconds(2));
    return 0;
}

// Start ended by itself: rethrows its exception, if any, so the process fails.
await startTask;
return 0;

static Eff<MaydayRobot> CreateRobotEff<RT>(
    TimeProvider timeProvider)
{
    var maydayRobotEff = 
        CreateMaydayRobotFactory<RT>().Bind(maydayFactory =>
        GetStartupMode<RT>().Bind(startupMode => 
            CreateGivenMode(startupMode, maydayFactory)));

    return maydayRobotEff;

    Eff<MaydayRobot> CreateGivenMode(StartupMode startupMode, MaydayRobotFactory maydayFactory)
    {
        return startupMode switch
        {
            StartupMode.Run => maydayFactory.CreateWithSwayBehavior(timeProvider),
            StartupMode.Train => maydayFactory.CreateWithBabyLegsBehaviorController(timeProvider),
            StartupMode.Keyboard when Console.IsInputRedirected =>
                Error.New("The Keyboard mode reads single keys: start it in a terminal, with its input not redirected."),
            StartupMode.Keyboard => maydayFactory.CreateWithKeyboardBehavior(
                new SystemKeyboard(), AnsiScreen.OfConsole(), timeProvider),
            _ => Error.New("Invalid startup mode: " + startupMode)
        };
    } 
}

static Eff<StartupMode> GetStartupMode<RT>()
{
    if (Environment.GetEnvironmentVariable("mayday_startup_mode") is not { } startupModeString)
        return Error.New("No startup mode specified in environment variable: mayday_startup_mode");
    
    if(!Enum.TryParse<StartupMode>(startupModeString, out var startupMode))
        return Error.New("Invalid startup mode: " + startupModeString);
    
    return Eff<StartupMode>.Pure(startupMode); 
}

static Eff<MaydayRobotFactory> CreateMaydayRobotFactory<RT>()
{
    // TODO handle that reading file can fail and will produce Error or EFF.Pure
    
    DirectoryInfo dirInfo = new(Path.Combine(AppContext.BaseDirectory));

    var legPostureByPositionMapFileRepo = LegPostureByPositionMapFileRepo.ForDefaultMapIn(dirInfo);
    var legPostureByPositionMap = legPostureByPositionMapFileRepo.Load();

    // The legs' regions of the map are saved beside it, so only a start after the map or the build changed builds them.
    var legRegionsRepo = LegRegionsFileRepo.ForDefaultMapIn(dirInfo);

    return Eff<MaydayRobotFactory>.Pure(new(legPostureByPositionMap, legRegionsRepo, new FailFastFatalErrorHandler()));
}
