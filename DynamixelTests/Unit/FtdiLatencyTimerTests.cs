using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Dynamixel.Internal;
using JetBrains.Annotations;
using Microsoft.Win32;
using UnitsNet;
using Xunit;

namespace DynamixelTests.Unit;

/// <summary>
/// Runs on a scratch key of the current user in place of the machine's registry, and never elevates: the elevated
/// command is recorded, and a fake writes what it would.
/// </summary>
[TestSubject(typeof(FtdiLatencyTimer))]
[SupportedOSPlatform("windows")]
public sealed class FtdiLatencyTimerTests : IDisposable
{
    const string SerialNumber = "FT2H2YMW";
    const string RobotAdapter = @"VID_0403+PID_6014+FT2H2YMWA\0000";
    const string OtherAdapter = @"VID_0403+PID_6001+A50285BIA\0000";
    static readonly Duration Wanted = Duration.FromMilliseconds(1);

    readonly string _scratchPath = $@"Software\MaydayTests\{Guid.NewGuid():N}";
    readonly RegistryKey _machine;
    readonly List<ProcessStartInfo> _runs = [];

    public FtdiLatencyTimerTests() => _machine = Registry.CurrentUser.CreateSubKey(_scratchPath);

    public void Dispose()
    {
        _machine.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_scratchPath);
    }

    [Fact]
    public void GivenAdapterAt16Ms_WhenEnsureAtMost1Ms_ThenSetsItElevatedAndRestartsOnlyThatAdapter()
    {
        // Given
        SetTimer(RobotAdapter, 16);
        SetTimer(OtherAdapter, 16);
        var timer = CreateTimer(() => SetTimer(RobotAdapter, 1));

        // When
        timer.EnsureAtMost(SerialNumber, Wanted);

        // Then
        var run = Assert.Single(_runs);
        Assert.Equal("runas", run.Verb);
        Assert.Equal("cmd.exe", run.FileName);
        Assert.Equal(
            $@"/c reg add ""HKLM\SYSTEM\CurrentControlSet\Enum\FTDIBUS\{RobotAdapter}\Device Parameters"" "
            + $@"/v LatencyTimer /t REG_DWORD /d 1 /f && pnputil /restart-device ""FTDIBUS\{RobotAdapter}""",
            run.Arguments);
    }

    [Fact]
    public void GivenAdapterAlreadyAt1Ms_WhenEnsureAtMost1Ms_ThenNeverAsksForAdministratorRights()
    {
        // Given
        SetTimer(RobotAdapter, 1);

        // When
        CreateTimer(() => { }).EnsureAtMost(SerialNumber, Wanted);

        // Then
        Assert.Empty(_runs);
    }

    [Fact]
    public void GivenAdapterNeverSeen_WhenEnsureAtMost1Ms_ThenDoesNothing()
    {
        // When
        CreateTimer(() => { }).EnsureAtMost(SerialNumber, Wanted);

        // Then
        Assert.Empty(_runs);
    }

    [Fact]
    public void GivenUserRefusesToElevate_WhenEnsureAtMost1Ms_ThenReturnsWithTheTimerUnchanged()
    {
        // Given
        SetTimer(RobotAdapter, 16);
        const int cancelledByTheUser = 1223;
        var timer = CreateTimer(() => throw new Win32Exception(cancelledByTheUser));

        // When
        timer.EnsureAtMost(SerialNumber, Wanted);

        // Then
        Assert.Single(_runs);
        using var parameters = _machine.OpenSubKey(ParametersOf(RobotAdapter));
        Assert.Equal(16, parameters!.GetValue(FtdiLatencyTimer.LatencyTimerName));
    }

    [Fact]
    public void GivenSettingWrittenButRestartFails_WhenEnsureAtMost1Ms_ThenWarns()
    {
        // Given
        SetTimer(RobotAdapter, 16);
        const int rebootRequired = 3010;
        var timer = CreateTimer(() => SetTimer(RobotAdapter, 1), rebootRequired);
        var console = Console.Out;
        using StringWriter written = new();

        // When
        Console.SetOut(TextWriter.Synchronized(written));
        try
        {
            timer.EnsureAtMost(SerialNumber, Wanted);
        }
        finally
        {
            Console.SetOut(console);
        }

        // Then
        Assert.Contains("Warning: setting the latency timer ended with exit code 3010", written.ToString());
    }

    [Fact]
    public void GivenProgram_WhenRun_ThenReturnsItsExitCode()
    {
        // When
        var exitCode = FtdiLatencyTimer.Run(new ProcessStartInfo("cmd.exe", "/c exit 3") { CreateNoWindow = true });

        // Then
        Assert.Equal(3, exitCode);
    }

    FtdiLatencyTimer CreateTimer(Action whenRun, int exitCode = 0) => new(_machine, startInfo =>
    {
        _runs.Add(startInfo);
        whenRun();
        return exitCode;
    });

    void SetTimer(string adapter, int milliseconds)
    {
        using var parameters = _machine.CreateSubKey(ParametersOf(adapter));
        parameters.SetValue(FtdiLatencyTimer.LatencyTimerName, milliseconds, RegistryValueKind.DWord);
    }

    static string ParametersOf(string adapter) => $@"{FtdiLatencyTimer.AdaptersKeyPath}\{adapter}\Device Parameters";
}
