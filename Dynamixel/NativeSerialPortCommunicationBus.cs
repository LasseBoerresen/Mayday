using System.Collections.Concurrent;
using System.Diagnostics;
using Dynamixel.Internal;
using Generic;
using LanguageExt;
using LanguageExt.Common;
using Microsoft.Win32;
using UnitsNet;
using static System.Console;
using static Dynamixel.LowLevelCommunicationBusNativeInterop;
using Error = LanguageExt.Common.Error;
using FTD2XX_NET;
using Duration = UnitsNet.Duration;

namespace Dynamixel;

// TODO this class should be a singleton, since it represents a single port. Also the dynamixel adapter.
public class NativeSerialPortCommunicationBus : CommunicationBus
{
    const int CommunicationSuccessCode = 0;
    readonly DynamixelPort _port;
    readonly object _lock = new();
    readonly IDictionary<ControlRegister, GroupNumber> _writeGroupsByControlRegister 
        = new Dictionary<ControlRegister, GroupNumber>();
    readonly IDictionary<ControlRegister, GroupNumber> _readGroupsByControlRegister 
        = new Dictionary<ControlRegister, GroupNumber>();
        
        

    internal NativeSerialPortCommunicationBus(DynamixelPort port)
    {
        _port = port;
    }

    static readonly BitRate BitRate = BitRate.FromBitsPerSecond(4000000);
    static readonly Duration PacketTimeOut = Duration.FromMilliseconds(2);
    static readonly Duration DeviceLatency = Duration.FromMilliseconds(1);
    
     
    // Check which port is being used on your controller
    // ex) Windows: "COM1"   Linux: "/dev/ttyUSB0" Mac: "/dev/tty.usbserial-*"
    const string FtdiDeviceSerialNumber = "FT2H2YMW";

    public void Write(IReadOnlyDictionary<Id, uint> valuesById, ControlRegister cr)
    {
        if (!valuesById.Any())
            return;
        
        lock (_lock)
        {
            var group = GetWriteGroupFor(cr);

            _port.GroupSyncWriteClearParam(group.Value);
            
            valuesById.ForEach(kvp =>
            {
                var dxl_addparam_result = _port.GroupSyncWriteAddParam(group.Value, kvp.Key, kvp.Value, cr.SizeInBytes);
                if (dxl_addparam_result != true)
                    throw new Exception($"[ID: {kvp.Key}] groupSyncWrite addparam failed");
            });

            // var sw = Stopwatch.StartNew();
            _port.GroupSyncWriteTxPacket(group.Value);
            // sw.Stop();
            // WriteLine($"Write time: {sw.Elapsed}");
            //
            // sw.Restart();
            CheckCommunicationResults(mode: nameof(Write), cr: cr);
            // WriteLine($"check Communication time: {sw.Elapsed}");
        }
    }

    public IReadOnlyDictionary<Id, uint> Read(IEnumerable<Id> ids, ControlRegister cr)
    {
        // TODO should probably check communication results of every command. 
        
        if(!ids.Any())
            return new Dictionary<Id, uint>();
        
        lock (_lock)
        {
            var group = GetReadGroupFor(cr);

            _port.GroupSyncReadClearParam(group.Value);
            
            ids.ForEach(id =>
            {
                var dxl_addparam_result = _port.GroupSyncReadAddParam(group.Value, id);
                if (dxl_addparam_result != true)
                    throw new Exception($"[ID: {id}] groupSyncRead addparam failed");
            });
            
            _port.GroupSyncReadTxRxPacket(group.Value);
            if (!CheckCommunicationResults(mode: nameof(Read), cr: cr))
                return ReadEachThatAnswers(ids, cr);

            var result = ids
                .Where(IsDataAvailableFor)
                .Select(id => (id, _port.GroupSyncReadGetData(group.Value, id, cr.Address, cr.SizeInBytes)))
                .ToDictionary();

            return result;

            // Local func
            bool IsDataAvailableFor(Id id)
            {
                var isAvailable = _port.GroupSyncReadIsAvailable(group.Value, id, cr.Address, cr.SizeInBytes);
                if (!isAvailable)
                    WriteLine($"{DateTime.UtcNow}: No data available for dxl_id {id} and control register {cr}");

                return isAvailable;
            }
        }
    }

    /// <remarks>
    /// Must be used within the lock of the original communication.
    /// </remarks>
    Dictionary<Id, uint> ReadEachThatAnswers(IEnumerable<Id> ids, ControlRegister cr)
    {
        // After a failed group read the SDK makes no actuator's data available, not even of those that answered: it
        // stops at the first missing status packet. So read each actuator on its own and leave out, and log, those
        // that do not answer, rather than throw, so one silent actuator does not stop the periodic joint driver. This
        // costs one round-trip per actuator, but only while a group read fails.
        Dictionary<Id, uint> valuesById = [];
        foreach (var id in ids)
        {
            var value = ReadBySize(id, cr);
            if (CheckCommunicationResults(nameof(Read), id, cr))
                valuesById[id] = value;
        }

        return valuesById;
    }

    GroupNumber GetWriteGroupFor(ControlRegister cr)
    {
        if (!_writeGroupsByControlRegister.ContainsKey(cr))
        {
            var groupId = _port.GroupSyncWrite(cr.Address, cr.SizeInBytes);
            _writeGroupsByControlRegister[cr] = new GroupNumber(groupId);
        }

        var group = _writeGroupsByControlRegister[cr];
        return group;
    }

    GroupNumber GetReadGroupFor(ControlRegister cr)
    {
        if (!_readGroupsByControlRegister.ContainsKey(cr))
        {
            var groupId = _port.GroupSyncRead(cr.Address, cr.SizeInBytes);
            _readGroupsByControlRegister[cr] = new GroupNumber(groupId);
        }
        
        var group = _readGroupsByControlRegister[cr];
        return group;
    }

    public void Write(Id id, ControlRegister cr, uint value)
    {
        lock(_lock)
        {
            WriteBySize(id, cr, value);

            CheckCommunicationResults(nameof(Write), id, cr, value);
        }
    }

    public uint? Read(Id id, ControlRegister cr)
    {
        lock (_lock)
        {
            var result = ReadBySize(id, cr);

            // After a failed transfer the SDK hands back 0, which would pass for a register value.
            return CheckCommunicationResults(nameof(Read), id, cr) ? result : null;
        }
    }

    public void Reboot(Id id)
    {
        lock (_lock)
        {
            try
            {
                _port.Reboot(id);
                CheckCommunicationResults(nameof(Reboot), id, Option<ControlRegister>.None);
            }
            catch (Exception e)
            {
                WriteLine("retrying reboot after 1s");
                Thread.Sleep(1000);
                _port.Reboot(id);
            }
        }
    }

    public bool Ping(Id id)
    {
        lock (_lock)
        {
            _port.Ping(id);

            // The actuator answered when its status packet arrived, even if that packet reports an error.
            return CheckCommunicationResults(nameof(Ping), id, Option<ControlRegister>.None);
        }
    }

    void WriteBySize(Id id, ControlRegister cr, uint value)
    {
        switch (cr.SizeInBytes)
        {
            case 1:
                _port.Write1ByteTxRx(id, cr.Address, (byte)value);
                break;
            case 2:
                _port.Write2ByteTxRx(id, cr.Address, (ushort)value);
                break;
            case 4:
                _port.Write4ByteTxRx(id, cr.Address, value);
                break;
            default:
                throw new NotSupportedException($"ControlRegister size not supported, got: {cr}");
        }
    }

    uint ReadBySize(Id id, ControlRegister cr)
    {
        switch (cr.SizeInBytes)
        {
            case 1:
                return _port.Read1ByteTxRx(id, cr.Address);
            case 2:
                return _port.Read2ByteTxRx(id, cr.Address);
            case 4:
                return _port.Read4ByteTxRx(id, cr.Address);
            default:
                throw new NotSupportedException($"ControlRegister size not supported, got: {cr}");
        }
    }

    /// <summary>
    /// Logs a failed transfer or an error in the received status packet, without throwing.
    /// </summary>
    /// <returns>Whether the last transfer succeeded, that is whether its packets were sent and any answer arrived.</returns>
    /// <remarks>
    /// Must be used withing the lock of the original communication
    /// </remarks>
    bool CheckCommunicationResults(
        string mode, // TODO mode should clearly not be a string, but TransmissionMode, write or read. 
        Option<Id> id = default,
        Option<ControlRegister> cr = default,
        Option<uint> value = default)
    {
        var crMessage = cr.Map(s => $"and control register {s}");
        var valueMessage = value.Map(s => $"and value {s}");
        var idMessage = id.Map(id => $"dxl_id {id}");
        var errorMessage = $"{mode} {idMessage.IfNone("all ids")} {crMessage.IfNone("")} {valueMessage.IfNone("")} gave error:\n";
        
        // TODO, perhaps do not throw, bug log error, or at least catch somwhere if this is not actually fatal.
        //  The whole robot should not crash from one little problem.
        //  It would be like people dying because they accidentally spoke at the same time. 
        var lastTxRxResult = _port.LastTxRxResult();
        if (lastTxRxResult != CommunicationSuccessCode)
            WriteLine($"{DateTime.UtcNow}: TxRxResult != SuccessCode: " + errorMessage + _port.DescribeTxRxResult(lastTxRxResult));
            // throw new(errorMessage + _port.DescribeTxRxResult(lastTxRxResult));

        var lastRxPacketError = _port.LastRxPacketError();
        if (lastRxPacketError != CommunicationSuccessCode)
            WriteLine($"{DateTime.UtcNow}: RxPacketError != SuccessCode: " + errorMessage + _port.DescribeRxPacketError(lastRxPacketError));
            // throw new(errorMessage + _port.DescribeRxPacketError(lastRxPacketError));

        return lastTxRxResult == CommunicationSuccessCode;
    }
    
    static Eff<Unit> OpenPort(PortNumber portNumber)
    {
        var wasSuccess = openPort(portNumber.Value);
        if (!wasSuccess)
            return new FailedToOpenPortException(portNumber);
        
        WriteLine($"Succeeded to open the port with: '{portNumber}'!");
        
        return Eff<Unit>.Pure(Unit.Default);
    }

    static Eff<Unit> SetPortBaudrate(PortNumber portNumber)
    {
        var wasSuccess = setBaudRate(portNumber.Value, (int)BitRate.BitsPerSecond);
        if (!wasSuccess)
            return Error.New($"Failed to set the port handler baudrate to: '{BitRate}'");
         
        WriteLine($"Succeeded to set the port handler baudrate to '{BitRate}'!");
        
        return Eff<Unit>.Pure(Unit.Default);
    }
    
    static Eff<Unit> SetPortPacketTimeOut(PortNumber portNumber)
    {
        setPacketTimeoutMSec(portNumber.Value, (uint)PacketTimeOut.Milliseconds);
        
        return Eff<Unit>.Pure(Unit.Default);
    }

    public void Dispose()
    {
        _port.Close();
        GC.SuppressFinalize(this);
    }

    public static Eff<NativeSerialPortCommunicationBus> CreateInitialized()
    {
        // Only built here. It runs below, right before the port opens: it may ask the user for administrator rights and
        // restart the adapter, which merely building the bus effect must never do.
        var ensureLowLatency = EnsureLatencyAtMost(DeviceLatency);

        return InitializePortHandlerAndGetNumber()
            .Bind(portNumber => InitializePacketHandler()
                .Bind(_ => ensureLowLatency)
                .Bind(_ => OpenPort(portNumber))
                .Bind(_ => SetPortBaudrate(portNumber))
                .Bind(_ => SetPortPacketTimeOut(portNumber))
                .Map(_ => new NativeSerialPortCommunicationBus(new NativeDynamixelPort(portNumber))));
    }

    static Eff<Unit> EnsureLatencyAtMost(Duration latency) => Prelude.liftEff(() =>
    {
        if (OperatingSystem.IsWindows())
            new FtdiLatencyTimer(Registry.LocalMachine, FtdiLatencyTimer.Run)
                .EnsureAtMost(FtdiDeviceSerialNumber, latency);

        return Unit.Default;
    });

    static Eff<Unit> InitializePacketHandler()
    {
        try
        {
            packetHandler();
        }
        catch (Exception e)
        {
            return Error.New($"Failed to initialize packet handler: {e.Message}");
        }
        
        return Eff<Unit>.Pure(Unit.Default);
    }

    static Eff<PortNumber> InitializePortHandlerAndGetNumber()
    {
        return GetComPortName()
            .Map(deviceName => new PortNumber(portHandler(deviceName)));
    }

    static Eff<string> GetComPortName()
    {
        var device = new FTDI();
        
        try
        {
            var comPortName = "";

            // Fin, not Eff: an Eff would run these calls only after the finally below has closed the device.
            // Note: Ensure DeviceName matches the FTDI Description string, 
            // not necessarily the COM port string.
            return FtdiStatus
                .Check(device.OpenBySerialNumber(FtdiDeviceSerialNumber), $"open device with SN '{FtdiDeviceSerialNumber}'")
                // OBS! COM ports only work on Windows. If on linux, implement
                // different lookup or use /dev/ttyUSB0 instead
                .Bind(_ => FtdiStatus.Check(device.GetCOMPort(out comPortName), "get COM port name"))
                .Map(_ => comPortName)
                .ToEff();
        }
        finally
        {
            if (device.IsOpen) 
                device.Close();
        }
    }
}