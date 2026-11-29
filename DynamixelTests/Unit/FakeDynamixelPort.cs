using System.Collections.Concurrent;
using Dynamixel;
using Dynamixel.Internal;

namespace DynamixelTests.Unit;

/// <summary>
/// A <see cref="DynamixelPort"/> without hardware: every actuator answers, except those passed to
/// <see cref="Silence"/>, whose transfers time out as the SDK reports it. Records the last transfer's result like the
/// SDK does. Like the SDK, a group read in which any actuator timed out makes no actuator's data available. Reads
/// return the value set with <see cref="SetValue"/>, or 0.
/// </summary>
/// <remarks>
/// The bus serializes its calls, but a test may silence an actuator while a periodic loop uses the bus, so
/// <see cref="Silence"/> and the count of sent group writes are safe from any thread.
/// </remarks>
sealed class FakeDynamixelPort : DynamixelPort
{
    public const int CommunicationSuccess = 0;

    // COMM_RX_TIMEOUT in the Dynamixel SDK: no status packet arrived.
    public const int RxTimeout = -3001;

    readonly List<byte> _groupReadIds = [];
    bool _lastGroupReadSucceeded;
    int _lastTxRxResult = CommunicationSuccess;
    byte _lastRxPacketError;

    readonly ConcurrentDictionary<byte, byte> _silentIds = new();
    readonly ConcurrentDictionary<(byte Id, ushort Address), uint> _values = new();
    int _groupWritesSent;

    /// <summary>From now on, transfers with the actuator <paramref name="id"/> time out.</summary>
    public void Silence(byte id) => _silentIds.TryAdd(id, id);

    /// <summary>From now on, reads of <paramref name="cr"/> from the actuator <paramref name="id"/> return <paramref name="value"/>.</summary>
    public void SetValue(byte id, ControlRegister cr, uint value) => _values[(id, cr.Address)] = value;

    /// <summary>How many group writes have been sent.</summary>
    public int GroupWritesSent => Volatile.Read(ref _groupWritesSent);

    /// <summary>The error byte in the status packet of every actuator that answers.</summary>
    public byte RxPacketErrorOfAnswers { get; set; }

    public int GroupSyncWrite(ushort startAddress, ushort dataLength) => 1;
    public void GroupSyncWriteClearParam(int group) { }
    public bool GroupSyncWriteAddParam(int group, byte id, uint data, ushort dataLength) => true;

    // A sync write gets no status packet, so the SDK reports success once the packet is sent.
    public void GroupSyncWriteTxPacket(int group)
    {
        Interlocked.Increment(ref _groupWritesSent);
        RecordAnswer();
    }

    public int GroupSyncRead(ushort startAddress, ushort dataLength) => 2;
    public void GroupSyncReadClearParam(int group) => _groupReadIds.Clear();

    public bool GroupSyncReadAddParam(int group, byte id)
    {
        _groupReadIds.Add(id);
        return true;
    }

    // The SDK's groupSyncReadRxPacket stops at the first actuator whose status packet does not arrive, and marks the
    // whole group's result as failed; groupSyncReadIsAvailable then returns false for every ID.
    public void GroupSyncReadTxRxPacket(int group)
    {
        _lastGroupReadSucceeded = !_groupReadIds.Any(IsSilent);
        if (_lastGroupReadSucceeded)
            RecordAnswer();
        else
            RecordTimeout();
    }

    public bool GroupSyncReadIsAvailable(int group, byte id, ushort address, ushort dataLength) =>
        _lastGroupReadSucceeded && _groupReadIds.Contains(id);

    public uint GroupSyncReadGetData(int group, byte id, ushort address, ushort dataLength) => ValueOf(id, address);

    public void Write1ByteTxRx(byte id, ushort address, byte data) => Transfer(id);
    public void Write2ByteTxRx(byte id, ushort address, ushort data) => Transfer(id);
    public void Write4ByteTxRx(byte id, ushort address, uint data) => Transfer(id);

    public byte Read1ByteTxRx(byte id, ushort address)
    {
        Transfer(id);
        return (byte)ValueOf(id, address);
    }

    public ushort Read2ByteTxRx(byte id, ushort address)
    {
        Transfer(id);
        return (ushort)ValueOf(id, address);
    }

    public uint Read4ByteTxRx(byte id, ushort address)
    {
        Transfer(id);
        return ValueOf(id, address);
    }

    public void Reboot(byte id) => Transfer(id);
    public void Ping(byte id) => Transfer(id);

    public int LastTxRxResult() => _lastTxRxResult;
    public byte LastRxPacketError() => _lastRxPacketError;
    public string DescribeTxRxResult(int result) => $"TxRx result {result}";
    public string DescribeRxPacketError(byte error) => $"Rx packet error {error}";
    public void Close() { }

    void Transfer(byte id)
    {
        if (IsSilent(id))
            RecordTimeout();
        else
            RecordAnswer();
    }

    bool IsSilent(byte id) => _silentIds.ContainsKey(id);

    // A silent actuator sends nothing, so the SDK hands back 0.
    uint ValueOf(byte id, ushort address) => IsSilent(id) ? 0 : _values.GetValueOrDefault((id, address));

    void RecordAnswer()
    {
        _lastTxRxResult = CommunicationSuccess;
        _lastRxPacketError = RxPacketErrorOfAnswers;
    }

    void RecordTimeout()
    {
        _lastTxRxResult = RxTimeout;
        _lastRxPacketError = 0;
    }
}
