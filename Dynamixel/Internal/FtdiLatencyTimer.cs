using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using UnitsNet;

namespace Dynamixel.Internal;

/// <summary>
/// The latency timer of an FTDI serial adapter in Windows: how long the adapter holds received bytes back before it
/// sends them to the computer, and so the least time every transfer that waits for an answer takes.
/// </summary>
/// <param name="machine">The registry root that holds the adapters' settings, <c>HKEY_LOCAL_MACHINE</c> on a real run.</param>
/// <param name="run">Runs a program to its end and returns its exit code, <see cref="Run"/> on a real run.</param>
[SupportedOSPlatform("windows")]
internal sealed class FtdiLatencyTimer(RegistryKey machine, Func<ProcessStartInfo, int> run)
{
    // The COM port driver takes its latency from here, not from the D2XX library: FTDI.SetLatency holds only until
    // that library closes the device, which it must before the COM port can open.
    internal const string AdaptersKeyPath = @"SYSTEM\CurrentControlSet\Enum\FTDIBUS";
    internal const string LatencyTimerName = "LatencyTimer";

    /// <summary>
    /// Makes sure the adapter with <paramref name="serialNumber"/> waits at most <paramref name="latency"/>. Returns at
    /// once when it already does. Otherwise Windows asks the user for administrator rights, the setting is written and
    /// the adapter restarted; Windows keeps it from then on. When that is refused or fails, writes a warning to the
    /// console and returns: the robot works at the old latency, only slower. Does nothing for an adapter Windows has
    /// never seen. The adapter's port must be closed.
    /// </summary>
    internal void EnsureAtMost(string serialNumber, Duration latency)
    {
        foreach (var instance in FindInstances(serialNumber))
        {
            if (IsAtMost(instance, latency))
                continue;

            Console.WriteLine(
                $"Setting the latency timer of serial adapter {serialNumber} to {latency}. "
                + "Windows asks for administrator rights, once per adapter.");
            TrySet(instance, latency);

            if (!IsAtMost(instance, latency))
                Console.WriteLine(
                    $"Warning: the latency timer of serial adapter {serialNumber} is still above {latency}, "
                    + "so the robot starts slowly.");
        }
    }

    // Paths below AdaptersKeyPath, as in VID_0403+PID_6014+<serial number><port letter>\0000.
    IReadOnlyList<string> FindInstances(string serialNumber)
    {
        using var adapters = machine.OpenSubKey(AdaptersKeyPath);
        if (adapters is null)
            return [];

        return
        [
            .. from adapterName in adapters.GetSubKeyNames()
            where adapterName.Contains($"+{serialNumber}", StringComparison.OrdinalIgnoreCase)
            from instanceName in SubKeyNamesOf(adapters, adapterName)
            select $@"{adapterName}\{instanceName}",
        ];
    }

    static string[] SubKeyNamesOf(RegistryKey parent, string name)
    {
        using var key = parent.OpenSubKey(name);
        return key?.GetSubKeyNames() ?? [];
    }

    bool IsAtMost(string instance, Duration latency)
    {
        using var parameters = machine.OpenSubKey(ParametersKeyPathOf(instance));
        return parameters?.GetValue(LatencyTimerName) is int milliseconds
            && Duration.FromMilliseconds(milliseconds) <= latency;
    }

    void TrySet(string instance, Duration latency)
    {
        // Only administrators may write the key, so another process does, elevated. The driver reads the setting when
        // the adapter starts, hence the restart.
        var command =
            $@"reg add ""HKLM\{ParametersKeyPathOf(instance)}"" /v {LatencyTimerName} /t REG_DWORD "
            + $@"/d {(int)latency.Milliseconds} /f && pnputil /restart-device ""FTDIBUS\{instance}""";
        try
        {
            var exitCode = run(new ProcessStartInfo("cmd.exe", $"/c {command}")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });

            // The setting may be written although the restart failed, and then no later run asks again.
            if (exitCode != 0)
                Console.WriteLine(
                    $"Warning: setting the latency timer ended with exit code {exitCode}. "
                    + "Unplug the adapter and plug it in again, or restart the computer.");
        }
        catch (Win32Exception exception)
        {
            // The user refused, or did not answer in time.
            Console.WriteLine($"The latency timer was not set: {exception.Message}");
        }
    }

    /// <summary>Starts the program, waits until it ends and returns its exit code.</summary>
    /// <exception cref="Win32Exception">It does not start, for example because the user refuses to elevate it.</exception>
    internal static int Run(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    static string ParametersKeyPathOf(string instance) => $@"{AdaptersKeyPath}\{instance}\Device Parameters";
}
